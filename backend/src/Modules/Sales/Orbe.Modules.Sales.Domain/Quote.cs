using Orbe.SharedKernel.Domain;
using Orbe.SharedKernel.Results;

namespace Orbe.Modules.Sales.Domain;

public enum QuoteStatus
{
    Open,
    Converted,
    Rejected,
}

public sealed record QuoteLine(Guid ItemId, Guid? VariantId, string Name, string? Sku, string Unit, decimal Quantity, decimal UnitPrice, decimal PromotionDiscount, string? Notes)
{
    public decimal Total => decimal.Round(Quantity * UnitPrice, 2, MidpointRounding.AwayFromZero) - PromotionDiscount;
}

/// <summary>
/// Orçamento (docs/20 §20.7): preços congelados até a validade. Ao converter dentro da validade, o pedido
/// mantém esses preços; vencido, o pedido é recalculado com os preços do dia (CA-SAL-02).
/// </summary>
public sealed class Quote : AggregateRoot<Guid>
{
    /// <summary>Chave do contador de orçamentos na tabela de sequências (separada da numeração de pedidos).</summary>
    public static readonly Guid SequenceKey = new("00000000-0000-0000-0000-0000000000a1");

    private List<QuoteLine> _lines = [];

    private Quote()
    {
    }

    private Quote(Guid tenantId, long number, DateTimeOffset now)
        : base(Ids.New(), tenantId)
    {
        Number = number;
        CreatedOn = now;
    }

    public long Number { get; private set; }

    public QuoteStatus Status { get; private set; }

    public Guid? CustomerId { get; private set; }

    public string? CustomerName { get; private set; }

    public string? CustomerPhone { get; private set; }

    public DateOnly ValidUntil { get; private set; }

    public decimal DiscountAmount { get; private set; }

    public decimal DeliveryFee { get; private set; }

    /// <summary>Condições comerciais (prazo de entrega, forma de pagamento, garantia).</summary>
    public string? Conditions { get; private set; }

    public string? Notes { get; private set; }

    public Guid? OrderId { get; private set; }

    public DateTimeOffset CreatedOn { get; private set; }

    public IReadOnlyList<QuoteLine> Lines => _lines;

    public decimal Subtotal => _lines.Sum(l => decimal.Round(l.Quantity * l.UnitPrice, 2, MidpointRounding.AwayFromZero));

    public decimal PromotionDiscounts => _lines.Sum(l => l.PromotionDiscount);

    public decimal Total => Subtotal - PromotionDiscounts - DiscountAmount + DeliveryFee;

    public bool IsExpired(DateOnly today) => today > ValidUntil;

    public static Result<Quote> Create(Guid tenantId, long number, DateTimeOffset now) => new Quote(tenantId, number, now);

    public Result Update(Guid? customerId, string? customerName, string? customerPhone, DateOnly validUntil, DateOnly today, IReadOnlyList<QuoteLine> lines, decimal discount, decimal deliveryFee, string? conditions, string? notes)
    {
        if (Status != QuoteStatus.Open)
        {
            return SalesErrors.QuoteClosed;
        }

        if (validUntil < today)
        {
            return SalesErrors.QuoteValidity;
        }

        if (lines.Count == 0)
        {
            return SalesErrors.Empty;
        }

        if (lines.Any(l => l.Quantity <= 0))
        {
            return SalesErrors.InvalidQuantity;
        }

        var baseValue = lines.Sum(l => decimal.Round(l.Quantity * l.UnitPrice, 2, MidpointRounding.AwayFromZero) - l.PromotionDiscount);
        if (discount < 0 || discount > baseValue || deliveryFee < 0)
        {
            return SalesErrors.InvalidDiscount;
        }

        CustomerId = customerId;
        CustomerName = string.IsNullOrWhiteSpace(customerName) ? null : customerName.Trim();
        CustomerPhone = string.IsNullOrWhiteSpace(customerPhone) ? null : customerPhone.Trim();
        ValidUntil = validUntil;
        _lines = [.. lines];
        DiscountAmount = decimal.Round(discount, 2, MidpointRounding.AwayFromZero);
        DeliveryFee = decimal.Round(deliveryFee, 2, MidpointRounding.AwayFromZero);
        Conditions = string.IsNullOrWhiteSpace(conditions) ? null : conditions.Trim();
        Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        return Result.Success();
    }

    public Result MarkConverted(Guid orderId)
    {
        if (Status != QuoteStatus.Open)
        {
            return SalesErrors.QuoteClosed;
        }

        Status = QuoteStatus.Converted;
        OrderId = orderId;
        return Result.Success();
    }

    public Result Reject()
    {
        if (Status != QuoteStatus.Open)
        {
            return SalesErrors.QuoteClosed;
        }

        Status = QuoteStatus.Rejected;
        return Result.Success();
    }
}
