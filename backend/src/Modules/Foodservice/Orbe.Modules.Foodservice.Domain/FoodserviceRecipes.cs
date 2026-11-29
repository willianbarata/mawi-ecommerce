using Orbe.SharedKernel.Domain;
using Orbe.SharedKernel.Results;

namespace Orbe.Modules.Foodservice.Domain;

// ============================================================
// Ficha técnica e CMV (F8-BE-08 / RN-INV-05 / CA-INV-02)
// ============================================================

/// <summary>Insumo da ficha: quantidade na unidade do insumo (kg, L, UN) por rendimento, com perda (%).</summary>
public sealed record RecipeIngredient(Guid ItemId, decimal Quantity, decimal LossPercent)
{
    /// <summary>Quantidade que sai do estoque, já com a perda (300 g com 10% de perda = 0,330 kg).</summary>
    public decimal Gross => decimal.Round(Quantity * (1 + LossPercent / 100m), 4, MidpointRounding.AwayFromZero);
}

public sealed class Recipe : AggregateRoot<Guid>
{
    private List<RecipeIngredient> _ingredients = [];

    private Recipe()
    {
    }

    private Recipe(Guid tenantId)
        : base(Ids.New(), tenantId)
    {
    }

    /// <summary>Prato (item do cardápio) e, opcionalmente, o tamanho (variação) — pizza grande ≠ broto.</summary>
    public Guid ItemId { get; private set; }

    public Guid? VariantId { get; private set; }

    /// <summary>Quantas porções a ficha rende (os insumos são divididos por ele).</summary>
    public decimal Yield { get; private set; } = 1;

    public string? Notes { get; private set; }

    /// <summary>RN-INV-05 é opcional por item: só baixa insumos quando ligado.</summary>
    public bool DeductStock { get; private set; } = true;

    public IReadOnlyList<RecipeIngredient> Ingredients => _ingredients;

    public static Result<Recipe> Create(Guid tenantId, Guid itemId, Guid? variantId, decimal yield, string? notes, bool deductStock, IReadOnlyList<RecipeIngredient> ingredients)
    {
        var recipe = new Recipe(tenantId) { ItemId = itemId, VariantId = variantId };
        var r = recipe.Update(yield, notes, deductStock, ingredients);
        return r.IsFailure ? r.Error : recipe;
    }

    public Result Update(decimal yield, string? notes, bool deductStock, IReadOnlyList<RecipeIngredient> ingredients)
    {
        if (yield <= 0 || yield > 1000 || ingredients.Count == 0 || ingredients.Count > 60
            || ingredients.Any(i => i.Quantity <= 0 || i.LossPercent is < 0 or > 90 || i.ItemId == ItemId)
            || ingredients.Select(i => i.ItemId).Distinct().Count() != ingredients.Count)
        {
            return FoodserviceErrors.InvalidRecipe;
        }

        Yield = yield;
        Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim()[..Math.Min(notes.Trim().Length, 500)];
        DeductStock = deductStock;
        _ingredients = ingredients.ToList();
        return Result.Success();
    }

    /// <summary>Insumos de <paramref name="portions"/> porções vendidas (CA-INV-02: 1 pizza grande com 300 g → 0,300 kg).</summary>
    public IReadOnlyList<(Guid ItemId, decimal Quantity)> Consumption(decimal portions) =>
        _ingredients.Select(i => (i.ItemId, decimal.Round(i.Gross * portions / Yield, 4, MidpointRounding.AwayFromZero))).ToList();

    /// <summary>Custo teórico de uma porção com os custos atuais dos insumos.</summary>
    public decimal PortionCost(IReadOnlyDictionary<Guid, decimal> unitCosts) =>
        decimal.Round(_ingredients.Sum(i => i.Gross * unitCosts.GetValueOrDefault(i.ItemId)) / Yield, 2, MidpointRounding.AwayFromZero);
}

/// <summary>Registro da baixa por pedido (idempotência do evento e base do relatório de CMV do período).</summary>
public sealed class RecipeConsumption : AggregateRoot<Guid>
{
    private RecipeConsumption()
    {
    }

    private RecipeConsumption(Guid tenantId)
        : base(Ids.New(), tenantId)
    {
    }

    public Guid OrderId { get; private set; }

    public DateTimeOffset At { get; private set; }

    /// <summary>Receita dos pratos com ficha nesse pedido.</summary>
    public decimal Revenue { get; private set; }

    /// <summary>Custo dos insumos baixados (custo do momento).</summary>
    public decimal Cost { get; private set; }

    public static RecipeConsumption Record(Guid tenantId, Guid orderId, decimal revenue, decimal cost, DateTimeOffset at) =>
        new(tenantId) { OrderId = orderId, Revenue = revenue, Cost = cost, At = at };
}
