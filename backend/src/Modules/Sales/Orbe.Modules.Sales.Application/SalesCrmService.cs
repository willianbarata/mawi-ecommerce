using Orbe.Application.Abstractions;
using Orbe.Application.Messaging;
using Orbe.Modules.Sales.Contracts;
using Orbe.Modules.Sales.Domain;
using Orbe.SharedKernel.Results;
using Orbe.SharedKernel.Time;

namespace Orbe.Modules.Sales.Application;

/// <summary>Leitura dos pedidos pagos por cliente (CRM).</summary>
public interface ISalesCrmReader
{
    Task<IReadOnlyList<Order>> ListPaidAsync(IReadOnlyCollection<Guid>? customerIds, DateTimeOffset? since, int take, CancellationToken cancellationToken);
}

internal sealed class SalesCrmService(ISalesCrmReader reader, IOrderRepository orders, IStoreCreditRepository credits, IDispatcher dispatcher, ITenantContext tenant, IClock clock) : ISalesCrmService
{
    private static DateTimeOffset At(Order o) => o.PlacedAt ?? o.CreatedOn;

    private static CustomerPurchase ToPurchase(Order o) =>
        new(o.Id, o.Number, o.CustomerId!.Value, o.Channel.ToString(), At(o), o.Total, o.CouponCode, o.Lines.Select(l => new CustomerPurchaseLine(l.ItemId, l.Name, l.Quantity, l.Total)).ToList());

    public async Task<IReadOnlyList<CustomerPurchaseStats>> GetCustomerStatsAsync(IReadOnlyCollection<Guid>? customerIds, CancellationToken cancellationToken) =>
        (await reader.ListPaidAsync(customerIds, null, 200_000, cancellationToken))
            .GroupBy(o => o.CustomerId!.Value)
            .Select(g => new CustomerPurchaseStats(g.Key, g.Count(), g.Sum(o => o.Total), g.Min(At), g.Max(At)))
            .ToList();

    public async Task<IReadOnlyList<CustomerPurchase>> GetPurchasesAsync(IReadOnlyCollection<Guid>? customerIds, DateTimeOffset? since, int take, CancellationToken cancellationToken) =>
        customerIds is { Count: 0 } ? [] : (await reader.ListPaidAsync(customerIds, since, take, cancellationToken)).OrderByDescending(At).Select(ToPurchase).ToList();

    public async Task<CustomerPurchase?> GetPaidPurchaseAsync(Guid orderId, CancellationToken cancellationToken)
    {
        var order = await orders.GetAsync(orderId, cancellationToken);
        return order is { CustomerId: not null, PaymentStatus: PaymentStatus.Paid } && order.Status != OrderStatus.Canceled ? ToPurchase(order) : null;
    }

    public async Task<Result> GrantStoreCreditAsync(Guid customerId, decimal amount, Guid reference, string description, CancellationToken cancellationToken)
    {
        if (amount <= 0)
        {
            return Error.Validation("sales.invalid_credit", "Valor do crédito deve ser positivo.");
        }

        var credit = await credits.GetByCustomerIdForUpdateAsync(customerId, cancellationToken);
        if (credit is null)
        {
            credit = new CustomerStoreCredit(tenant.RequireTenantId(), customerId);
            credits.Add(credit);
        }

        credit.Credit(decimal.Round(amount, 2), reference, description, clock.UtcNow);
        await credits.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<Result<CrmCreatedQuote>> CreateQuoteAsync(Guid customerId, IReadOnlyList<CrmQuoteLine> lines, string? notes, CancellationToken cancellationToken)
    {
        var quote = await dispatcher.Send(new SaveQuoteCommand(null, lines.Select(l => new OrderLineRequest(l.ItemId, null, l.Quantity)).ToList(), CustomerId: customerId, Notes: notes), cancellationToken);
        return quote.IsFailure ? quote.Error : new CrmCreatedQuote(quote.Value.Id, quote.Value.Number, quote.Value.Total);
    }
}
