using Orbe.SharedKernel.Domain;
using Orbe.SharedKernel.Results;

namespace Orbe.Modules.Sales.Domain;

public enum CouponKind
{
    Percent,
    Amount,
    FreeShipping,
}

/// <summary>Resultado da validação: o desconto que o cupom dá neste pedido.</summary>
public sealed record CouponApplication(string Code, decimal Discount, bool FreeShipping, string Description);

/// <summary>
/// Cupom (docs/20 §20.7): código, tipo, valor, mínimo, limite de uso total/por cliente, primeira compra,
/// vigência e canais. O uso conta quando o pedido sai do rascunho.
/// </summary>
public sealed class Coupon : AggregateRoot<Guid>
{
    private List<string> _channels = [];

    private Coupon()
    {
    }

    private Coupon(Guid tenantId, string code)
        : base(Ids.New(), tenantId) => Code = code;

    public string Code { get; private set; } = string.Empty;

    public string? Description { get; private set; }

    public CouponKind Kind { get; private set; }

    public decimal Value { get; private set; }

    public decimal? MinimumOrder { get; private set; }

    /// <summary>Teto do desconto percentual (ex.: 10% até R$ 30).</summary>
    public decimal? MaxDiscount { get; private set; }

    public int? MaxUses { get; private set; }

    public int? MaxUsesPerCustomer { get; private set; }

    public bool FirstPurchaseOnly { get; private set; }

    public DateTimeOffset? ValidFrom { get; private set; }

    public DateTimeOffset? ValidUntil { get; private set; }

    public bool IsActive { get; private set; } = true;

    public int Uses { get; private set; }

    /// <summary>Vazio = todos os canais.</summary>
    public IReadOnlyList<string> Channels => _channels;

    public static string NormalizeCode(string code) => new string(code.Trim().ToUpperInvariant().Where(char.IsLetterOrDigit).ToArray());

    public static Result<Coupon> Create(Guid tenantId, string code)
    {
        var normalized = NormalizeCode(code ?? string.Empty);
        return normalized.Length is < 3 or > 30 ? SalesErrors.InvalidCouponCode : new Coupon(tenantId, normalized);
    }

    public Result Update(string? description, CouponKind kind, decimal value, decimal? minimumOrder, decimal? maxDiscount, int? maxUses, int? maxUsesPerCustomer, bool firstPurchaseOnly, DateTimeOffset? validFrom, DateTimeOffset? validUntil, IEnumerable<string> channels, bool isActive)
    {
        if ((kind == CouponKind.Percent && (value <= 0 || value > 100)) || (kind == CouponKind.Amount && value <= 0) || minimumOrder < 0 || maxDiscount <= 0 || maxUses < 1 || maxUsesPerCustomer < 1)
        {
            return SalesErrors.InvalidCoupon;
        }

        if (validFrom is { } from && validUntil is { } until && until <= from)
        {
            return SalesErrors.InvalidCoupon;
        }

        Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        Kind = kind;
        Value = kind == CouponKind.FreeShipping ? 0 : value;
        MinimumOrder = minimumOrder;
        MaxDiscount = kind == CouponKind.Percent ? maxDiscount : null;
        MaxUses = maxUses;
        MaxUsesPerCustomer = maxUsesPerCustomer;
        FirstPurchaseOnly = firstPurchaseOnly;
        ValidFrom = validFrom;
        ValidUntil = validUntil;
        _channels = channels.Select(c => c.Trim().ToLowerInvariant()).Where(c => c.Length > 0).Distinct().ToList();
        IsActive = isActive;
        return Result.Success();
    }

    /// <summary>
    /// Confere as regras e calcula o desconto sobre o valor dos itens (já com promoções).
    /// <paramref name="customerUses"/> e <paramref name="customerOrders"/> vêm do histórico do cliente (null = cliente avulso).
    /// </summary>
    public Result<CouponApplication> Evaluate(decimal itemsValue, string? channel, DateTimeOffset now, int? customerUses, int? customerOrders)
    {
        if (!IsActive || (ValidFrom is { } from && now < from) || (ValidUntil is { } until && now >= until))
        {
            return SalesErrors.CouponExpired;
        }

        if (MaxUses is { } max && Uses >= max)
        {
            return SalesErrors.CouponExhausted;
        }

        if (_channels.Count > 0 && (channel is null || !_channels.Contains(channel)))
        {
            return SalesErrors.CouponChannel;
        }

        if (MinimumOrder is { } min && itemsValue < min)
        {
            return SalesErrors.CouponMinimum(min);
        }

        if (MaxUsesPerCustomer is { } perCustomer || FirstPurchaseOnly)
        {
            if (customerUses is null || customerOrders is null)
            {
                return SalesErrors.CouponNeedsCustomer;
            }

            if (MaxUsesPerCustomer is { } limit && customerUses >= limit)
            {
                return SalesErrors.CouponCustomerLimit;
            }

            if (FirstPurchaseOnly && customerOrders > 0)
            {
                return SalesErrors.CouponFirstPurchase;
            }
        }

        var discount = Kind switch
        {
            CouponKind.Percent => decimal.Round(itemsValue * Value / 100m, 2, MidpointRounding.AwayFromZero),
            CouponKind.Amount => Value,
            _ => 0m,
        };
        if (MaxDiscount is { } cap)
        {
            discount = Math.Min(discount, cap);
        }

        discount = Math.Min(discount, itemsValue);
        var text = Kind switch
        {
            CouponKind.Percent => $"{Value:0.##}% de desconto",
            CouponKind.Amount => $"R$ {Value:0.00} de desconto",
            _ => "Frete grátis",
        };
        return new CouponApplication(Code, discount, Kind == CouponKind.FreeShipping, Description ?? text);
    }

    public void RegisterUse() => Uses++;
}
