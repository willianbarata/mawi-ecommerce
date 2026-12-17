using Mawi.Application.Abstractions;
using Mawi.Application.Messaging;
using Mawi.Modules.Catalog.Contracts;
using Mawi.Modules.Foodservice.Domain;
using Mawi.SharedKernel.Results;
using Mawi.SharedKernel.Time;

namespace Mawi.Modules.Foodservice.Application;

// ============================================================
// Encomendas (F8-BE-07 / CA-FOOD-07)
// ============================================================

public interface IPreorderRepository
{
    Task<IReadOnlyList<PreorderProduct>> ListProductsAsync(CancellationToken cancellationToken);

    Task<PreorderProduct?> GetProductAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<Preorder>> ListAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken);

    Task<Preorder?> GetAsync(Guid id, CancellationToken cancellationToken);

    Task<Preorder?> GetByTokenAsync(string token, CancellationToken cancellationToken);

    void Add<T>(T entity)
        where T : class;

    void Remove<T>(T entity)
        where T : class;

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

public sealed record PreorderProductDto(Guid Id, Guid ItemId, string ItemName, int LeadTimeHours, int DailyCapacity, decimal DepositPercent, bool IsActive);

public sealed record PreorderLineDto(Guid ItemId, string Name, decimal Quantity, decimal UnitPrice, decimal Total, string? Notes, IReadOnlyList<string> Modifiers);

public sealed record PreorderDto(
    Guid Id,
    string Token,
    string CustomerName,
    string CustomerPhone,
    DateOnly ReadyDate,
    TimeOnly? ReadyTime,
    string? Notes,
    decimal Total,
    decimal Deposit,
    decimal Paid,
    decimal Balance,
    string Status,
    string Source,
    DateTimeOffset CreatedAt,
    IReadOnlyList<PreorderLineDto> Lines);

public sealed record ProductionItemDto(string Name, decimal Quantity, int Orders);

public sealed record ProductionPlanDto(DateOnly Date, IReadOnlyList<ProductionItemDto> Items, IReadOnlyList<PreorderDto> Preorders);

public sealed record PublicPreorderProductDto(Guid ItemId, string Name, int LeadTimeHours, decimal DepositPercent, IReadOnlyList<DateOnly> AvailableDates);

public sealed record PublicPreorderDto(string Token, string CustomerName, DateOnly ReadyDate, TimeOnly? ReadyTime, decimal Total, decimal Deposit, decimal Paid, string Status, IReadOnlyList<PreorderLineDto> Lines);

internal static class PreorderMapping
{
    private static PreorderLineDto Line(PreorderLine l) => new(l.ItemId, l.Name, l.Quantity, l.UnitPrice, l.Total, l.Notes, l.ModifierLabels);

    public static PreorderDto ToDto(Preorder p) =>
        new(p.Id, p.Token, p.CustomerName, p.CustomerPhone, p.ReadyDate, p.ReadyTime, p.Notes, p.Total, p.Deposit, p.Paid, p.Balance, p.Status.ToString(), p.Source, p.CreatedAt, p.Lines.Select(Line).ToList());

    public static PublicPreorderDto ToPublic(Preorder p) =>
        new(p.Token, p.CustomerName, p.ReadyDate, p.ReadyTime, p.Total, p.Deposit, p.Paid, p.Status.ToString(), p.Lines.Select(Line).ToList());
}

/// <summary>Capacidade: unidades do produto já encomendadas no dia (encomendas não canceladas).</summary>
internal sealed class PreorderCapacity(IPreorderRepository repository)
{
    public async Task<Func<Guid, DateOnly, decimal>> LoadAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        var orders = (await repository.ListAsync(from, to, cancellationToken)).Where(p => p.Status != PreorderStatus.Canceled).ToList();
        return (itemId, date) => orders.Where(o => o.ReadyDate == date).SelectMany(o => o.Lines).Where(l => l.ItemId == itemId).Sum(l => l.Quantity);
    }
}

public sealed record ListPreorderProductsQuery : IQuery<IReadOnlyList<PreorderProductDto>>;

internal sealed class ListPreorderProductsHandler(IPreorderRepository repository, ICatalogMenu menu) : IQueryHandler<ListPreorderProductsQuery, IReadOnlyList<PreorderProductDto>>
{
    public async Task<Result<IReadOnlyList<PreorderProductDto>>> Handle(ListPreorderProductsQuery r, CancellationToken cancellationToken)
    {
        var names = (await menu.GetMenuAsync(SalesChannels.Menu, cancellationToken)).Items.ToDictionary(i => i.Id, i => i.Name);
        IReadOnlyList<PreorderProductDto> list = (await repository.ListProductsAsync(cancellationToken))
            .Select(p => new PreorderProductDto(p.Id, p.ItemId, names.GetValueOrDefault(p.ItemId, "—"), p.LeadTimeHours, p.DailyCapacity, p.DepositPercent, p.IsActive))
            .OrderBy(p => p.ItemName).ToList();
        return Result.Success(list);
    }
}

public sealed record SavePreorderProductCommand(Guid? Id, Guid ItemId, int LeadTimeHours, int DailyCapacity, decimal DepositPercent, bool IsActive = true) : ICommand<PreorderProductDto>;

internal sealed class SavePreorderProductHandler(IPreorderRepository repository, ICatalogMenu menu, ITenantContext tenant) : ICommandHandler<SavePreorderProductCommand, PreorderProductDto>
{
    public async Task<Result<PreorderProductDto>> Handle(SavePreorderProductCommand r, CancellationToken cancellationToken)
    {
        var item = (await menu.GetMenuAsync(SalesChannels.Menu, cancellationToken)).Items.FirstOrDefault(i => i.Id == r.ItemId);
        if (item is null)
        {
            return FoodserviceErrors.ItemUnavailable;
        }

        var all = await repository.ListProductsAsync(cancellationToken);
        PreorderProduct product;
        if (r.Id is { } id)
        {
            product = all.FirstOrDefault(p => p.Id == id)!;
            if (product is null)
            {
                return FoodserviceErrors.NotFound;
            }

            var updated = product.Update(r.LeadTimeHours, r.DailyCapacity, r.DepositPercent, r.IsActive);
            if (updated.IsFailure)
            {
                return updated.Error;
            }
        }
        else
        {
            if (all.Any(p => p.ItemId == r.ItemId))
            {
                return Error.Conflict("foodservice.preorder_product_exists", "Este item já está nas encomendas.");
            }

            var created = PreorderProduct.Create(tenant.RequireTenantId(), r.ItemId, r.LeadTimeHours, r.DailyCapacity, r.DepositPercent, r.IsActive);
            if (created.IsFailure)
            {
                return created.Error;
            }

            product = created.Value;
            repository.Add(product);
        }

        await repository.SaveChangesAsync(cancellationToken);
        return new PreorderProductDto(product.Id, product.ItemId, item.Name, product.LeadTimeHours, product.DailyCapacity, product.DepositPercent, product.IsActive);
    }
}

public sealed record DeletePreorderProductCommand(Guid Id) : ICommand;

internal sealed class DeletePreorderProductHandler(IPreorderRepository repository) : ICommandHandler<DeletePreorderProductCommand>
{
    public async Task<Result> Handle(DeletePreorderProductCommand r, CancellationToken cancellationToken)
    {
        var product = await repository.GetProductAsync(r.Id, cancellationToken);
        if (product is null)
        {
            return FoodserviceErrors.NotFound;
        }

        repository.Remove(product);
        await repository.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

/// <summary>
/// Encomenda (painel ou loja): só itens de encomenda; a data respeita a maior antecedência (CA-FOOD-07) e a capacidade
/// do dia; preço do servidor e sinal = maior % entre os itens.
/// </summary>
public sealed record CreatePreorderCommand(string CustomerName, string CustomerPhone, DateOnly ReadyDate, TimeOnly? ReadyTime, string? Notes, IReadOnlyList<TabItemRequest> Items, string Source = "panel") : ICommand<PreorderDto>;

internal sealed class CreatePreorderHandler(IPreorderRepository repository, PreorderCapacity capacity, TabPricer pricer, ITenantContext tenant, IClock clock) : ICommandHandler<CreatePreorderCommand, PreorderDto>
{
    public async Task<Result<PreorderDto>> Handle(CreatePreorderCommand r, CancellationToken cancellationToken)
    {
        var items = r.Items ?? [];
        if (items.Count is 0 or > 30)
        {
            return FoodserviceErrors.Empty;
        }

        var products = (await repository.ListProductsAsync(cancellationToken)).Where(p => p.IsActive).ToDictionary(p => p.ItemId);
        if (items.Any(i => !products.ContainsKey(i.ItemId)))
        {
            return FoodserviceErrors.NotPreorderable;
        }

        var now = FoodserviceSettings.ToLocal(clock.UtcNow);
        var lead = items.Max(i => products[i.ItemId].LeadTimeHours);
        if (!PreorderRules.DateAllowed(r.ReadyDate, r.ReadyTime, now, lead))
        {
            return FoodserviceErrors.PreorderTooSoon;
        }

        var used = await capacity.LoadAsync(r.ReadyDate, r.ReadyDate, cancellationToken);
        foreach (var group in items.GroupBy(i => i.ItemId))
        {
            var cap = products[group.Key].DailyCapacity;
            if (cap > 0 && used(group.Key, r.ReadyDate) + group.Sum(i => i.Quantity) > cap)
            {
                return FoodserviceErrors.PreorderFull;
            }
        }

        var priced = await pricer.PriceAsync(items, TabItemStatus.Pending, r.Source, null, cancellationToken);
        if (priced.IsFailure)
        {
            return priced.Error;
        }

        var lines = priced.Value.Select(i => new PreorderLine(i.ItemId, i.VariantId, i.Name, i.Quantity, i.UnitPrice, i.Total, i.Notes, i.Modifiers, i.ModifierLabels)).ToList();
        var deposit = items.Max(i => products[i.ItemId].DepositPercent);
        var created = Preorder.Create(tenant.RequireTenantId(), r.CustomerName, r.CustomerPhone, r.ReadyDate, r.ReadyTime, r.Notes, lines, deposit, r.Source, clock.UtcNow);
        if (created.IsFailure)
        {
            return created.Error;
        }

        repository.Add(created.Value);
        await repository.SaveChangesAsync(cancellationToken);
        return PreorderMapping.ToDto(created.Value);
    }
}

public sealed record ListPreordersQuery(DateOnly? From, DateOnly? To) : IQuery<IReadOnlyList<PreorderDto>>;

internal sealed class ListPreordersHandler(IPreorderRepository repository, IClock clock) : IQueryHandler<ListPreordersQuery, IReadOnlyList<PreorderDto>>
{
    public async Task<Result<IReadOnlyList<PreorderDto>>> Handle(ListPreordersQuery r, CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime(FoodserviceSettings.ToLocal(clock.UtcNow));
        var from = r.From ?? today;
        var to = r.To ?? from.AddDays(30);
        IReadOnlyList<PreorderDto> list = (await repository.ListAsync(from, to, cancellationToken)).OrderBy(p => p.ReadyDate).ThenBy(p => p.ReadyTime).Select(PreorderMapping.ToDto).ToList();
        return Result.Success(list);
    }
}

public sealed record AddPreorderPaymentCommand(Guid Id, string Method, decimal Amount) : ICommand<PreorderDto>;

internal sealed class AddPreorderPaymentHandler(IPreorderRepository repository, IClock clock) : ICommandHandler<AddPreorderPaymentCommand, PreorderDto>
{
    private static readonly string[] Methods = ["Cash", "Pix", "CreditCard", "DebitCard"];

    public async Task<Result<PreorderDto>> Handle(AddPreorderPaymentCommand r, CancellationToken cancellationToken)
    {
        var preorder = await repository.GetAsync(r.Id, cancellationToken);
        if (preorder is null)
        {
            return FoodserviceErrors.NotFound;
        }

        var method = Methods.FirstOrDefault(m => string.Equals(m, r.Method, StringComparison.OrdinalIgnoreCase));
        if (method is null)
        {
            return FoodserviceErrors.PaymentUnavailable;
        }

        var paid = preorder.AddPayment(method, r.Amount, clock.UtcNow);
        if (paid.IsFailure)
        {
            return paid.Error;
        }

        await repository.SaveChangesAsync(cancellationToken);
        return PreorderMapping.ToDto(preorder);
    }
}

public sealed record AdvancePreorderCommand(Guid Id, string Status) : ICommand<PreorderDto>;

internal sealed class AdvancePreorderHandler(IPreorderRepository repository) : ICommandHandler<AdvancePreorderCommand, PreorderDto>
{
    public async Task<Result<PreorderDto>> Handle(AdvancePreorderCommand r, CancellationToken cancellationToken)
    {
        var preorder = await repository.GetAsync(r.Id, cancellationToken);
        if (preorder is null)
        {
            return FoodserviceErrors.NotFound;
        }

        if (!Enum.TryParse<PreorderStatus>(r.Status, true, out var target))
        {
            return FoodserviceErrors.InvalidTransition;
        }

        var advanced = preorder.Advance(target);
        if (advanced.IsFailure)
        {
            return advanced.Error;
        }

        await repository.SaveChangesAsync(cancellationToken);
        return PreorderMapping.ToDto(preorder);
    }
}

/// <summary>Plano de produção do dia: quantidades somadas das encomendas confirmadas (sem as que esperam sinal).</summary>
public sealed record ProductionPlanQuery(DateOnly Date) : IQuery<ProductionPlanDto>;

internal sealed class ProductionPlanHandler(IPreorderRepository repository) : IQueryHandler<ProductionPlanQuery, ProductionPlanDto>
{
    public async Task<Result<ProductionPlanDto>> Handle(ProductionPlanQuery r, CancellationToken cancellationToken)
    {
        var orders = (await repository.ListAsync(r.Date, r.Date, cancellationToken))
            .Where(p => p.Status is PreorderStatus.Confirmed or PreorderStatus.InProduction or PreorderStatus.Ready)
            .OrderBy(p => p.ReadyTime).ToList();
        var items = orders.SelectMany(o => o.Lines.Select(l => (Order: o.Id, Key: string.Join(" · ", new[] { l.Name }.Concat(l.ModifierLabels)), l.Quantity)))
            .GroupBy(x => x.Key)
            .Select(g => new ProductionItemDto(g.Key, g.Sum(x => x.Quantity), g.Select(x => x.Order).Distinct().Count()))
            .OrderBy(x => x.Name).ToList();
        return new ProductionPlanDto(r.Date, items, orders.Select(PreorderMapping.ToDto).ToList());
    }
}

// ---------- Público (loja): datas disponíveis e encomenda ----------

public sealed record GetPreorderOptionsQuery : IQuery<IReadOnlyList<PublicPreorderProductDto>>;

/// <summary>CA-FOOD-07: só aparecem as datas que respeitam a antecedência e ainda têm capacidade.</summary>
internal sealed class GetPreorderOptionsHandler(IPreorderRepository repository, PreorderCapacity capacity, ICatalogMenu menu, IClock clock) : IQueryHandler<GetPreorderOptionsQuery, IReadOnlyList<PublicPreorderProductDto>>
{
    public async Task<Result<IReadOnlyList<PublicPreorderProductDto>>> Handle(GetPreorderOptionsQuery r, CancellationToken cancellationToken)
    {
        const int days = 30;
        var now = FoodserviceSettings.ToLocal(clock.UtcNow);
        var today = DateOnly.FromDateTime(now);
        var used = await capacity.LoadAsync(today, today.AddDays(days), cancellationToken);
        var items = (await menu.GetMenuAsync(SalesChannels.Menu, cancellationToken)).Items.Where(i => i.Available).ToDictionary(i => i.Id);
        IReadOnlyList<PublicPreorderProductDto> list = (await repository.ListProductsAsync(cancellationToken))
            .Where(p => p.IsActive && items.ContainsKey(p.ItemId))
            .Select(p => new PublicPreorderProductDto(p.ItemId, items[p.ItemId].Name, p.LeadTimeHours, p.DepositPercent,
                PreorderRules.AvailableDates(now, p.LeadTimeHours, days, d => p.DailyCapacity == 0 || used(p.ItemId, d) < p.DailyCapacity)))
            .OrderBy(p => p.Name).ToList();
        return Result.Success(list);
    }
}

public sealed record GetPublicPreorderQuery(string Token) : IQuery<PublicPreorderDto>;

internal sealed class GetPublicPreorderHandler(IPreorderRepository repository) : IQueryHandler<GetPublicPreorderQuery, PublicPreorderDto>
{
    public async Task<Result<PublicPreorderDto>> Handle(GetPublicPreorderQuery r, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(r.Token) || r.Token.Length != 32)
        {
            return FoodserviceErrors.NotFound;
        }

        var preorder = await repository.GetByTokenAsync(r.Token.ToLowerInvariant(), cancellationToken);
        return preorder is null ? FoodserviceErrors.NotFound : PreorderMapping.ToPublic(preorder);
    }
}

public sealed record PlacePublicPreorderCommand(string CustomerName, string CustomerPhone, DateOnly ReadyDate, TimeOnly? ReadyTime, string? Notes, IReadOnlyList<TabItemRequest> Items) : ICommand<PublicPreorderDto>;

internal sealed class PlacePublicPreorderHandler(IDispatcher dispatcher, IPreorderRepository repository) : ICommandHandler<PlacePublicPreorderCommand, PublicPreorderDto>
{
    public async Task<Result<PublicPreorderDto>> Handle(PlacePublicPreorderCommand r, CancellationToken cancellationToken)
    {
        var created = await dispatcher.Send(new CreatePreorderCommand(r.CustomerName, r.CustomerPhone, r.ReadyDate, r.ReadyTime, r.Notes, r.Items, "store"), cancellationToken);
        if (created.IsFailure)
        {
            return created.Error;
        }

        var preorder = await repository.GetAsync(created.Value.Id, cancellationToken);
        return PreorderMapping.ToPublic(preorder!);
    }
}
