using Mawi.SharedKernel.Domain;
using Mawi.SharedKernel.Results;

namespace Mawi.Modules.Sales.Domain;

public enum ReturnStatus
{
    Pending = 0,
    Completed = 1,
    Canceled = 2,
}

public enum RefundMethod
{
    StoreCredit = 0,
    Cash = 1,
    Reversal = 2,
}

public enum ReturnDestination
{
    Restock = 0,
    Loss = 1,
}

public sealed class ReturnLine : Entity<Guid>
{
    private List<OrderKitComponent> _kitComponents = [];

    private ReturnLine()
    {
    }

    public ReturnLine(
        Guid? orderLineId,
        Guid itemId,
        Guid? variantId,
        string name,
        string? sku,
        decimal quantity,
        decimal unitPrice,
        ReturnDestination destination,
        bool trackStock,
        IEnumerable<OrderKitComponent>? kitComponents = null)
        : base(Ids.New())
    {
        OrderLineId = orderLineId;
        ItemId = itemId;
        VariantId = variantId;
        Name = name;
        Sku = sku;
        Quantity = quantity;
        UnitPrice = unitPrice;
        Destination = destination;
        TrackStock = trackStock;
        if (kitComponents is not null)
        {
            _kitComponents = kitComponents.ToList();
        }
    }

    public Guid? OrderLineId { get; private set; }

    public Guid ItemId { get; private set; }

    public Guid? VariantId { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public string? Sku { get; private set; }

    public decimal Quantity { get; private set; }

    public decimal UnitPrice { get; private set; }

    public decimal Total => decimal.Round(Quantity * UnitPrice, 2, MidpointRounding.AwayFromZero);

    public ReturnDestination Destination { get; private set; }

    public bool TrackStock { get; private set; }

    public IReadOnlyList<OrderKitComponent> KitComponents => _kitComponents;
}

/// <summary>
/// F3-BE-04: Trocas e devoluções (CA-SAL-03).
/// Vincula o pedido original e, em caso de troca, a nova venda gerada.
/// </summary>
public sealed class Return : AggregateRoot<Guid>
{
    /// <summary>Chave do contador de devoluções na tabela de sequências.</summary>
    public static readonly Guid SequenceKey = new("00000000-0000-0000-0000-0000000000a2");

    private List<ReturnLine> _lines = [];

    private Return()
    {
    }

    private Return(
        Guid tenantId,
        long number,
        Guid orderId,
        Guid? exchangeOrderId,
        Guid? customerId,
        string? customerName,
        RefundMethod refundMethod,
        string reason,
        DateTimeOffset now,
        Guid? createdBy)
        : base(Ids.New(), tenantId)
    {
        Number = number;
        OrderId = orderId;
        ExchangeOrderId = exchangeOrderId;
        CustomerId = customerId;
        CustomerName = customerName;
        RefundMethod = refundMethod;
        Reason = reason;
        Status = ReturnStatus.Completed;
        CreatedOn = now;
        CompletedAt = now;
        CreatedBy = createdBy;
    }

    public long Number { get; private set; }

    public Guid OrderId { get; private set; }

    public Guid? ExchangeOrderId { get; private set; }

    public Guid? CustomerId { get; private set; }

    public string? CustomerName { get; private set; }

    public ReturnStatus Status { get; private set; }

    public RefundMethod RefundMethod { get; private set; }

    public string Reason { get; private set; } = string.Empty;

    public decimal Total => _lines.Sum(l => l.Total);

    public DateTimeOffset CreatedOn { get; private set; }

    public DateTimeOffset? CompletedAt { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public IReadOnlyList<ReturnLine> Lines => _lines;

    public static Result<Return> Create(
        Guid tenantId,
        long number,
        Guid orderId,
        Guid? exchangeOrderId,
        Guid? customerId,
        string? customerName,
        RefundMethod refundMethod,
        string reason,
        IEnumerable<ReturnLine> lines,
        DateTimeOffset now,
        Guid? createdBy)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            return SalesErrors.ReturnReasonRequired;
        }

        var lineList = lines.ToList();
        if (lineList.Count == 0)
        {
            return SalesErrors.ReturnEmpty;
        }

        if (lineList.Any(l => l.Quantity <= 0))
        {
            return SalesErrors.InvalidQuantity;
        }

        var ret = new Return(tenantId, number, orderId, exchangeOrderId, customerId, customerName, refundMethod, reason.Trim(), now, createdBy)
        {
            _lines = lineList,
        };

        ret.Raise(new ReturnCompleted(ret.Id, orderId, exchangeOrderId, ret.Total));
        return ret;
    }

    public void LinkExchangeOrder(Guid newOrderId)
    {
        ExchangeOrderId = newOrderId;
    }
}

public sealed record ReturnCompleted(Guid ReturnId, Guid OrderId, Guid? ExchangeOrderId, decimal Total) : DomainEvent;
