using Mawi.Application.Abstractions;
using Mawi.Application.Events;
using Mawi.Application.Messaging;
using Mawi.Modules.Catalog.Contracts;
using Mawi.Modules.Foodservice.Domain;
using Mawi.Modules.Inventory.Contracts;
using Mawi.Modules.Sales.Contracts;
using Mawi.SharedKernel.Results;
using Mawi.SharedKernel.Time;

namespace Mawi.Modules.Foodservice.Application;

// ============================================================
// Ficha técnica, CMV teórico e baixa de insumos (F8-BE-08)
// ============================================================

public interface IRecipeRepository
{
    Task<IReadOnlyList<Recipe>> ListAsync(CancellationToken cancellationToken);

    Task<Recipe?> GetAsync(Guid id, CancellationToken cancellationToken);

    Task<bool> ConsumedAsync(Guid orderId, CancellationToken cancellationToken);

    Task<IReadOnlyList<RecipeConsumption>> ListConsumptionsAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);

    void Add<T>(T entity)
        where T : class;

    void Remove<T>(T entity)
        where T : class;

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

public sealed record RecipeIngredientDto(Guid ItemId, string Name, string Unit, decimal Quantity, decimal LossPercent, decimal UnitCost, decimal Cost);

public sealed record RecipeDto(
    Guid Id,
    Guid ItemId,
    Guid? VariantId,
    string ItemName,
    decimal Yield,
    string? Notes,
    bool DeductStock,
    IReadOnlyList<RecipeIngredientDto> Ingredients,
    decimal PortionCost,
    decimal Price,
    decimal CmvPercent,
    decimal MarginPercent);

public sealed record RecipeIngredientRequest(Guid ItemId, decimal Quantity, decimal LossPercent);

public sealed record CmvReportDto(DateOnly From, DateOnly To, int Orders, decimal Revenue, decimal Cost, decimal CmvPercent);

internal sealed class RecipeCosting(ICatalogQueries catalog)
{
    public async Task<IReadOnlyList<RecipeDto>> ToDtosAsync(IReadOnlyList<Recipe> recipes, CancellationToken cancellationToken)
    {
        var ids = recipes.SelectMany(r => r.Ingredients.Select(i => i.ItemId).Append(r.ItemId)).Distinct().ToList();
        var items = (await catalog.GetCostsAsync(ids, cancellationToken)).ToDictionary(i => i.ItemId);
        var variantPrices = (await catalog.GetForSaleAsync(recipes.Where(r => r.VariantId is not null).Select(r => (r.ItemId, r.VariantId)), cancellationToken))
            .ToDictionary(s => (s.ItemId, s.VariantId), s => (s.Price, s.Name));
        var costs = items.ToDictionary(i => i.Key, i => i.Value.CostPrice ?? 0m);
        return recipes.Select(r =>
        {
            var dish = items.GetValueOrDefault(r.ItemId);
            var (price, name) = r.VariantId is { } v && variantPrices.TryGetValue((r.ItemId, v), out var vp) ? vp : (dish?.Price ?? 0m, dish?.Name ?? "—");
            var portion = r.PortionCost(costs);
            var cmv = price > 0 ? decimal.Round(portion / price * 100m, 1) : 0m;
            return new RecipeDto(r.Id, r.ItemId, r.VariantId, name, r.Yield, r.Notes, r.DeductStock,
                r.Ingredients.Select(i =>
                {
                    var it = items.GetValueOrDefault(i.ItemId);
                    var unitCost = it?.CostPrice ?? 0m;
                    return new RecipeIngredientDto(i.ItemId, it?.Name ?? "—", it?.Unit ?? "", i.Quantity, i.LossPercent, unitCost, decimal.Round(i.Gross * unitCost / r.Yield, 2));
                }).ToList(),
                portion, price, cmv, price > 0 ? 100m - cmv : 0m);
        }).OrderBy(r => r.ItemName).ToList();
    }
}

public sealed record ListRecipesQuery : IQuery<IReadOnlyList<RecipeDto>>;

internal sealed class ListRecipesHandler(IRecipeRepository repository, RecipeCosting costing) : IQueryHandler<ListRecipesQuery, IReadOnlyList<RecipeDto>>
{
    public async Task<Result<IReadOnlyList<RecipeDto>>> Handle(ListRecipesQuery r, CancellationToken cancellationToken) =>
        Result.Success(await costing.ToDtosAsync(await repository.ListAsync(cancellationToken), cancellationToken));
}

/// <summary>Cria ou substitui a ficha do prato (e tamanho). Insumos precisam existir no catálogo.</summary>
public sealed record SaveRecipeCommand(Guid ItemId, Guid? VariantId, decimal Yield, string? Notes, bool DeductStock, IReadOnlyList<RecipeIngredientRequest> Ingredients) : ICommand<RecipeDto>;

internal sealed class SaveRecipeHandler(IRecipeRepository repository, ICatalogQueries catalog, RecipeCosting costing, ITenantContext tenant) : ICommandHandler<SaveRecipeCommand, RecipeDto>
{
    public async Task<Result<RecipeDto>> Handle(SaveRecipeCommand r, CancellationToken cancellationToken)
    {
        var ingredients = (r.Ingredients ?? []).Select(i => new RecipeIngredient(i.ItemId, i.Quantity, i.LossPercent)).ToList();
        var known = (await catalog.GetCostsAsync(ingredients.Select(i => i.ItemId).Append(r.ItemId), cancellationToken)).Select(i => i.ItemId).ToHashSet();
        if (!known.Contains(r.ItemId) || ingredients.Any(i => !known.Contains(i.ItemId)))
        {
            return FoodserviceErrors.NotFound;
        }

        var recipe = (await repository.ListAsync(cancellationToken)).FirstOrDefault(x => x.ItemId == r.ItemId && x.VariantId == r.VariantId);
        if (recipe is null)
        {
            var created = Recipe.Create(tenant.RequireTenantId(), r.ItemId, r.VariantId, r.Yield, r.Notes, r.DeductStock, ingredients);
            if (created.IsFailure)
            {
                return created.Error;
            }

            recipe = created.Value;
            repository.Add(recipe);
        }
        else
        {
            var updated = recipe.Update(r.Yield, r.Notes, r.DeductStock, ingredients);
            if (updated.IsFailure)
            {
                return updated.Error;
            }
        }

        await repository.SaveChangesAsync(cancellationToken);
        return (await costing.ToDtosAsync([recipe], cancellationToken))[0];
    }
}

public sealed record DeleteRecipeCommand(Guid Id) : ICommand;

internal sealed class DeleteRecipeHandler(IRecipeRepository repository) : ICommandHandler<DeleteRecipeCommand>
{
    public async Task<Result> Handle(DeleteRecipeCommand r, CancellationToken cancellationToken)
    {
        var recipe = await repository.GetAsync(r.Id, cancellationToken);
        if (recipe is null)
        {
            return FoodserviceErrors.NotFound;
        }

        repository.Remove(recipe);
        await repository.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

/// <summary>CMV do período: custo dos insumos baixados ÷ receita dos pratos com ficha.</summary>
public sealed record CmvReportQuery(DateOnly From, DateOnly To) : IQuery<CmvReportDto>;

internal sealed class CmvReportHandler(IRecipeRepository repository) : IQueryHandler<CmvReportQuery, CmvReportDto>
{
    public async Task<Result<CmvReportDto>> Handle(CmvReportQuery r, CancellationToken cancellationToken)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(FoodserviceSettings.TimeZoneId);
        DateTimeOffset Utc(DateOnly d) => new DateTimeOffset(d.ToDateTime(TimeOnly.MinValue), zone.GetUtcOffset(d.ToDateTime(TimeOnly.MinValue))).ToUniversalTime();
        var list = await repository.ListConsumptionsAsync(Utc(r.From), Utc(r.To.AddDays(1)), cancellationToken);
        var revenue = list.Sum(c => c.Revenue);
        var cost = list.Sum(c => c.Cost);
        return new CmvReportDto(r.From, r.To, list.Count, revenue, cost, revenue > 0 ? decimal.Round(cost / revenue * 100m, 1) : 0m);
    }
}

/// <summary>
/// RN-INV-05 / CA-INV-02: pedido concluído baixa os insumos das fichas dos pratos vendidos (uma vez por pedido,
/// mesmo que o evento chegue de novo) e guarda receita e custo para o CMV do período.
/// </summary>
internal sealed class RecipeConsumptionHandler(IRecipeRepository repository, ISalesFiscalQueries sales, ICatalogQueries catalog, IInventoryService inventory, ITenantContext tenant, IClock clock)
    : IIntegrationEventHandler<OrderCompletedIntegrationEvent>
{
    public async Task Handle(OrderCompletedIntegrationEvent e, CancellationToken cancellationToken)
    {
        var recipes = (await repository.ListAsync(cancellationToken)).Where(r => r.DeductStock).ToList();
        if (recipes.Count == 0 || await repository.ConsumedAsync(e.OrderId, cancellationToken))
        {
            return;
        }

        var order = await sales.GetOrderAsync(e.OrderId, cancellationToken);
        if (order is null)
        {
            return;
        }

        var consumption = new Dictionary<Guid, decimal>();
        var revenue = 0m;
        foreach (var line in order.Lines)
        {
            var recipe = recipes.FirstOrDefault(r => r.ItemId == line.ItemId && r.VariantId == line.VariantId)
                         ?? recipes.FirstOrDefault(r => r.ItemId == line.ItemId && r.VariantId is null);
            if (recipe is null)
            {
                continue;
            }

            revenue += line.Total;
            foreach (var (itemId, quantity) in recipe.Consumption(line.Quantity))
            {
                consumption[itemId] = consumption.GetValueOrDefault(itemId) + quantity;
            }
        }

        if (consumption.Count == 0)
        {
            return;
        }

        var costs = (await catalog.GetCostsAsync(consumption.Keys, cancellationToken)).ToDictionary(c => c.ItemId);
        var tracked = consumption.Where(c => costs.GetValueOrDefault(c.Key)?.TrackStock == true).Select(c => new StockRequestLine(c.Key, null, c.Value)).ToList();
        if (tracked.Count > 0)
        {
            await inventory.IssueAsync(null, tracked, StockDocumentTypes.RecipeConsumption, e.OrderId, cancellationToken);
        }

        var cost = decimal.Round(consumption.Sum(c => c.Value * (costs.GetValueOrDefault(c.Key)?.CostPrice ?? 0m)), 2);
        repository.Add(RecipeConsumption.Record(tenant.RequireTenantId(), e.OrderId, revenue, cost, clock.UtcNow));
        await repository.SaveChangesAsync(cancellationToken);
    }
}
