using Mawi.SharedKernel.Domain;
using Mawi.SharedKernel.Results;

namespace Mawi.Modules.Catalog.Domain;

/// <summary>Preço de um item/variante numa tabela, com faixa de quantidade (atacado: a partir de 10 un.).</summary>
public sealed record PriceListEntry(Guid ItemId, Guid? VariantId, decimal MinQuantity, decimal Price);

/// <summary>
/// Tabela de preço por contexto (RN-CAT-02): cliente &gt; segmento (etiqueta do cliente) &gt; canal &gt; unidade.
/// Sem nenhum filtro preenchido vale para todos, com a menor prioridade.
/// </summary>
public sealed class PriceList : AggregateRoot<Guid>
{
    private List<PriceListEntry> _entries = [];

    private PriceList()
    {
    }

    private PriceList(Guid tenantId)
        : base(Ids.New(), tenantId)
    {
    }

    public string Name { get; private set; } = string.Empty;

    public Guid? CustomerId { get; private set; }

    /// <summary>Etiqueta do cliente que dá direito à tabela (ex.: "revenda", "atacado").</summary>
    public string? CustomerTag { get; private set; }

    public string? Channel { get; private set; }

    public Guid? EstablishmentId { get; private set; }

    public DateTimeOffset? ValidFrom { get; private set; }

    public DateTimeOffset? ValidUntil { get; private set; }

    public bool IsActive { get; private set; }

    public IReadOnlyList<PriceListEntry> Entries => _entries;

    /// <summary>Quanto maior, mais específica (cliente 4, segmento 3, canal 2, unidade 1, geral 0).</summary>
    public int Specificity => CustomerId is not null ? 4 : CustomerTag is not null ? 3 : Channel is not null ? 2 : EstablishmentId is not null ? 1 : 0;

    public static Result<PriceList> Create(Guid tenantId, string name, Guid? customerId, string? customerTag, string? channel, Guid? establishmentId, DateTimeOffset? validFrom, DateTimeOffset? validUntil, IEnumerable<PriceListEntry> entries)
    {
        var list = new PriceList(tenantId);
        var r = list.Update(name, customerId, customerTag, channel, establishmentId, validFrom, validUntil, true, entries);
        return r.IsFailure ? r.Error : list;
    }

    public Result Update(string name, Guid? customerId, string? customerTag, string? channel, Guid? establishmentId, DateTimeOffset? validFrom, DateTimeOffset? validUntil, bool isActive, IEnumerable<PriceListEntry> entries)
    {
        name = name?.Trim() ?? string.Empty;
        if (name.Length is 0 or > 120)
        {
            return PricingErrors.InvalidName;
        }

        if (validFrom is not null && validUntil is not null && validUntil <= validFrom)
        {
            return PricingErrors.InvalidPeriod;
        }

        var list = entries.ToList();
        if (list.Any(e => e.Price < 0 || e.MinQuantity <= 0))
        {
            return PricingErrors.InvalidEntry;
        }

        if (list.GroupBy(e => (e.ItemId, e.VariantId, e.MinQuantity)).Any(g => g.Count() > 1))
        {
            return PricingErrors.DuplicatedEntry;
        }

        Name = name;
        CustomerId = customerId;
        CustomerTag = string.IsNullOrWhiteSpace(customerTag) ? null : customerTag.Trim().ToLowerInvariant();
        Channel = string.IsNullOrWhiteSpace(channel) ? null : channel.Trim().ToLowerInvariant();
        EstablishmentId = establishmentId;
        ValidFrom = validFrom?.ToUniversalTime();
        ValidUntil = validUntil?.ToUniversalTime();
        IsActive = isActive;
        _entries = list.Select(e => e with { Price = decimal.Round(e.Price, 2) }).ToList();
        return Result.Success();
    }

    public bool AppliesTo(PricingContext context) =>
        IsActive
        && (ValidFrom is null || context.At >= ValidFrom)
        && (ValidUntil is null || context.At < ValidUntil)
        && (CustomerId is null || CustomerId == context.CustomerId)
        && (CustomerTag is null || context.CustomerTags.Contains(CustomerTag))
        && (Channel is null || Channel == context.Channel)
        && (EstablishmentId is null || EstablishmentId == context.EstablishmentId);

    /// <summary>Preço para a quantidade: maior faixa atingida; variante sem preço próprio usa o do item.</summary>
    public decimal? PriceFor(Guid itemId, Guid? variantId, decimal quantity)
    {
        var candidates = _entries.Where(e => e.ItemId == itemId && e.MinQuantity <= quantity).ToList();
        var forVariant = candidates.Where(e => e.VariantId == variantId && variantId is not null).ToList();
        var pool = forVariant.Count > 0 ? forVariant : candidates.Where(e => e.VariantId is null).ToList();
        return pool.OrderByDescending(e => e.MinQuantity).FirstOrDefault()?.Price;
    }
}

public enum PromotionKind
{
    /// <summary>Desconto percentual sobre o preço.</summary>
    Percent = 0,

    /// <summary>Desconto em reais por unidade.</summary>
    Amount = 1,

    /// <summary>Leve X pague Y (as unidades mais baratas saem de graça).</summary>
    BuyXPayY = 2,

    /// <summary>Preço fixo promocional por unidade.</summary>
    FixedPrice = 3,

    /// <summary>Frete grátis quando o pedido tem itens elegíveis.</summary>
    FreeShipping = 4,
}

/// <summary>Promoção com escopo (itens, categorias, canais), vigência, dias e horário ("happy hour").</summary>
public sealed class Promotion : AggregateRoot<Guid>
{
    private List<Guid> _itemIds = [];
    private List<Guid> _categoryIds = [];
    private List<string> _channels = [];
    private List<int> _daysOfWeek = [];

    private Promotion()
    {
    }

    private Promotion(Guid tenantId)
        : base(Ids.New(), tenantId)
    {
    }

    public string Name { get; private set; } = string.Empty;

    public PromotionKind Kind { get; private set; }

    /// <summary>Percentual (0–100), valor em reais ou preço fixo, conforme o tipo.</summary>
    public decimal Value { get; private set; }

    public int? BuyQuantity { get; private set; }

    public int? PayQuantity { get; private set; }

    public IReadOnlyList<Guid> ItemIds => _itemIds;

    public IReadOnlyList<Guid> CategoryIds => _categoryIds;

    public IReadOnlyList<string> Channels => _channels;

    /// <summary>0 = domingo ... 6 = sábado. Vazio = todos os dias.</summary>
    public IReadOnlyList<int> DaysOfWeek => _daysOfWeek;

    public TimeOnly? StartTime { get; private set; }

    public TimeOnly? EndTime { get; private set; }

    public DateTimeOffset? ValidFrom { get; private set; }

    public DateTimeOffset? ValidUntil { get; private set; }

    /// <summary>Limite de unidades com desconto por pedido.</summary>
    public int? MaxUnitsPerOrder { get; private set; }

    public bool IsActive { get; private set; }

    public static Result<Promotion> Create(Guid tenantId, PromotionDefinition d)
    {
        var p = new Promotion(tenantId);
        var r = p.Update(d, true);
        return r.IsFailure ? r.Error : p;
    }

    public Result Update(PromotionDefinition d, bool isActive)
    {
        var name = d.Name?.Trim() ?? string.Empty;
        if (name.Length is 0 or > 120)
        {
            return PricingErrors.InvalidName;
        }

        var valueOk = d.Kind switch
        {
            PromotionKind.Percent => d.Value is > 0 and <= 100,
            PromotionKind.Amount or PromotionKind.FixedPrice => d.Value >= 0,
            PromotionKind.BuyXPayY => d.BuyQuantity is >= 2 && d.PayQuantity is >= 1 && d.PayQuantity < d.BuyQuantity,
            _ => true,
        };
        if (!valueOk)
        {
            return PricingErrors.InvalidPromotionValue;
        }

        if (d.ValidFrom is not null && d.ValidUntil is not null && d.ValidUntil <= d.ValidFrom)
        {
            return PricingErrors.InvalidPeriod;
        }

        if ((d.StartTime is null) != (d.EndTime is null) || (d.StartTime is not null && d.StartTime == d.EndTime))
        {
            return PricingErrors.InvalidHours;
        }

        if (d.DaysOfWeek?.Any(x => x is < 0 or > 6) == true || d.MaxUnitsPerOrder is <= 0)
        {
            return PricingErrors.InvalidPromotionValue;
        }

        Name = name;
        Kind = d.Kind;
        Value = decimal.Round(d.Value, 2);
        BuyQuantity = d.Kind == PromotionKind.BuyXPayY ? d.BuyQuantity : null;
        PayQuantity = d.Kind == PromotionKind.BuyXPayY ? d.PayQuantity : null;
        _itemIds = d.ItemIds?.Distinct().ToList() ?? [];
        _categoryIds = d.CategoryIds?.Distinct().ToList() ?? [];
        _channels = d.Channels?.Select(c => c.Trim().ToLowerInvariant()).Where(c => c.Length > 0).Distinct().ToList() ?? [];
        _daysOfWeek = d.DaysOfWeek?.Distinct().Order().ToList() ?? [];
        StartTime = d.StartTime;
        EndTime = d.EndTime;
        ValidFrom = d.ValidFrom?.ToUniversalTime();
        ValidUntil = d.ValidUntil?.ToUniversalTime();
        MaxUnitsPerOrder = d.MaxUnitsPerOrder;
        IsActive = isActive;
        return Result.Success();
    }

    /// <summary>Vigência, canal, dia da semana e horário (no fuso do negócio; aceita virar a meia-noite).</summary>
    public bool IsLive(PricingContext context)
    {
        if (!IsActive || (ValidFrom is not null && context.At < ValidFrom) || (ValidUntil is not null && context.At >= ValidUntil))
        {
            return false;
        }

        if (_channels.Count > 0 && (context.Channel is null || !_channels.Contains(context.Channel)))
        {
            return false;
        }

        var local = TimeZoneInfo.ConvertTime(context.At, context.TimeZone);
        if (_daysOfWeek.Count > 0)
        {
            // Faixa que vira a meia-noite conta para o dia em que começou.
            var day = StartTime is { } s && EndTime is { } e && e < s && TimeOnly.FromDateTime(local.DateTime) < e ? local.AddDays(-1).DayOfWeek : local.DayOfWeek;
            if (!_daysOfWeek.Contains((int)day))
            {
                return false;
            }
        }

        if (StartTime is { } start && EndTime is { } end)
        {
            var now = TimeOnly.FromDateTime(local.DateTime);
            return start < end ? now >= start && now < end : now >= start || now < end;
        }

        return true;
    }

    public bool Covers(PricedLine line) =>
        (_itemIds.Count == 0 && _categoryIds.Count == 0)
        || _itemIds.Contains(line.ItemId)
        || (line.CategoryId is { } c && _categoryIds.Contains(c));
}

public sealed record PromotionDefinition(
    string Name,
    PromotionKind Kind,
    decimal Value,
    int? BuyQuantity = null,
    int? PayQuantity = null,
    IReadOnlyList<Guid>? ItemIds = null,
    IReadOnlyList<Guid>? CategoryIds = null,
    IReadOnlyList<string>? Channels = null,
    IReadOnlyList<int>? DaysOfWeek = null,
    TimeOnly? StartTime = null,
    TimeOnly? EndTime = null,
    DateTimeOffset? ValidFrom = null,
    DateTimeOffset? ValidUntil = null,
    int? MaxUnitsPerOrder = null);

/// <summary>Contexto da cotação: quem compra, por onde, onde e quando.</summary>
public sealed record PricingContext(DateTimeOffset At, string? Channel, Guid? EstablishmentId, Guid? CustomerId, IReadOnlySet<string> CustomerTags, TimeZoneInfo TimeZone);

/// <summary>Linha a precificar (preço base já resolvido pelo item/variante).</summary>
public sealed record PricedLine(int Index, Guid ItemId, Guid? VariantId, Guid? CategoryId, decimal Quantity, decimal BasePrice);

public sealed record LineQuote(int Index, Guid ItemId, Guid? VariantId, decimal Quantity, decimal BasePrice, decimal UnitPrice, Guid? PriceListId, decimal Discount, Guid? PromotionId, string? PromotionName, decimal Total);

public sealed record PriceQuoteResult(IReadOnlyList<LineQuote> Lines, decimal Subtotal, decimal Discount, decimal Total, bool FreeShipping, IReadOnlyList<Guid> AppliedPromotions);

/// <summary>
/// Motor de preço efetivo (RN-CAT-02): preço base → tabela de preço mais específica do contexto → promoção.
/// Promoções não acumulam numa mesma linha: escolhe-se, de forma gulosa, a que dá mais desconto entre as linhas ainda livres.
/// </summary>
public static class PriceEngine
{
    public static PriceQuoteResult Quote(PricingContext context, IReadOnlyList<PricedLine> lines, IEnumerable<PriceList> priceLists, IEnumerable<Promotion> promotions)
    {
        var lists = priceLists.Where(l => l.AppliesTo(context)).OrderByDescending(l => l.Specificity).ThenByDescending(l => l.ValidFrom).ToList();

        // 1) Preço de tabela: a mais específica que tiver preço para o item.
        var unit = new Dictionary<int, (decimal Price, Guid? ListId)>();
        foreach (var line in lines)
        {
            unit[line.Index] = (line.BasePrice, null);
            foreach (var list in lists)
            {
                if (list.PriceFor(line.ItemId, line.VariantId, line.Quantity) is { } price)
                {
                    unit[line.Index] = (price, list.Id);
                    break;
                }
            }
        }

        // 2) Promoções.
        var live = promotions.Where(p => p.IsLive(context)).ToList();
        var discount = lines.ToDictionary(l => l.Index, _ => 0m);
        var promoOf = new Dictionary<int, Promotion>();
        var freeShipping = false;
        var applied = new List<Guid>();
        var candidates = live.Where(p => p.Kind != PromotionKind.FreeShipping).ToList();

        while (candidates.Count > 0)
        {
            var free = lines.Where(l => !promoOf.ContainsKey(l.Index)).ToList();
            var best = candidates
                .Select(p => (Promotion: p, Discounts: Evaluate(p, free.Where(p.Covers).ToList(), unit)))
                .Select(x => (x.Promotion, x.Discounts, Total: x.Discounts.Values.Sum()))
                .Where(x => x.Total > 0)
                .OrderByDescending(x => x.Total)
                .ThenBy(x => x.Promotion.Id)
                .FirstOrDefault();
            if (best.Promotion is null)
            {
                break;
            }

            foreach (var (index, value) in best.Discounts)
            {
                discount[index] = value;
                promoOf[index] = best.Promotion;
            }

            applied.Add(best.Promotion.Id);
            candidates.Remove(best.Promotion);
        }

        var shipping = live.FirstOrDefault(p => p.Kind == PromotionKind.FreeShipping && lines.Any(p.Covers));
        if (shipping is not null)
        {
            freeShipping = true;
            applied.Add(shipping.Id);
        }

        var quoted = lines.Select(l =>
        {
            var (price, listId) = unit[l.Index];
            var gross = decimal.Round(price * l.Quantity, 2);
            var d = Math.Min(discount[l.Index], gross);
            promoOf.TryGetValue(l.Index, out var promo);
            return new LineQuote(l.Index, l.ItemId, l.VariantId, l.Quantity, l.BasePrice, price, listId, d, promo?.Id, promo?.Name, gross - d);
        }).ToList();

        var subtotal = quoted.Sum(q => decimal.Round(q.UnitPrice * q.Quantity, 2));
        var totalDiscount = quoted.Sum(q => q.Discount);
        return new PriceQuoteResult(quoted, subtotal, totalDiscount, subtotal - totalDiscount, freeShipping, applied);
    }

    /// <summary>Desconto (em reais) que a promoção daria em cada linha elegível.</summary>
    private static Dictionary<int, decimal> Evaluate(Promotion p, IReadOnlyList<PricedLine> eligible, Dictionary<int, (decimal Price, Guid? ListId)> unit)
    {
        var result = new Dictionary<int, decimal>();
        if (eligible.Count == 0)
        {
            return result;
        }

        if (p.Kind == PromotionKind.BuyXPayY)
        {
            // Unidades inteiras do grupo; as mais baratas ficam de graça.
            var units = eligible.SelectMany(l => Enumerable.Repeat((l.Index, Price: unit[l.Index].Price), (int)decimal.Floor(l.Quantity))).OrderBy(u => u.Price).ToList();
            var freeUnits = units.Count / p.BuyQuantity!.Value * (p.BuyQuantity.Value - p.PayQuantity!.Value);
            if (p.MaxUnitsPerOrder is { } max)
            {
                freeUnits = Math.Min(freeUnits, max);
            }

            foreach (var u in units.Take(freeUnits))
            {
                result[u.Index] = result.GetValueOrDefault(u.Index) + u.Price;
            }

            return result;
        }

        var remaining = p.MaxUnitsPerOrder is { } limit ? (decimal)limit : decimal.MaxValue;
        foreach (var line in eligible.OrderByDescending(l => unit[l.Index].Price))
        {
            var qty = Math.Min(line.Quantity, remaining);
            if (qty <= 0)
            {
                break;
            }

            remaining -= qty;
            var price = unit[line.Index].Price;
            var perUnit = p.Kind switch
            {
                PromotionKind.Percent => price * p.Value / 100m,
                PromotionKind.Amount => Math.Min(p.Value, price),
                PromotionKind.FixedPrice => Math.Max(0, price - p.Value),
                _ => 0,
            };
            var value = decimal.Round(perUnit * qty, 2);
            if (value > 0)
            {
                result[line.Index] = value;
            }
        }

        return result;
    }
}

public static class PricingErrors
{
    public static readonly Error InvalidName = Error.Validation("catalog.pricing.invalid_name", "Informe o nome (até 120 caracteres).");
    public static readonly Error InvalidPeriod = Error.Validation("catalog.pricing.invalid_period", "O fim da vigência deve ser depois do início.");
    public static readonly Error InvalidEntry = Error.Validation("catalog.pricing.invalid_entry", "Preço não pode ser negativo e a quantidade mínima deve ser maior que zero.");
    public static readonly Error DuplicatedEntry = Error.Validation("catalog.pricing.duplicated_entry", "O mesmo item aparece duas vezes com a mesma quantidade mínima.");
    public static readonly Error InvalidPromotionValue = Error.Validation("catalog.pricing.invalid_promotion", "Valores da promoção inválidos (percentual de 0 a 100; leve X pague Y com X maior que Y).");
    public static readonly Error InvalidHours = Error.Validation("catalog.pricing.invalid_hours", "Informe início e fim do horário (diferentes).");
    public static readonly Error PriceListNotFound = Error.NotFound("catalog.price_list_not_found", "Tabela de preço não encontrada.");
    public static readonly Error PromotionNotFound = Error.NotFound("catalog.promotion_not_found", "Promoção não encontrada.");
}
