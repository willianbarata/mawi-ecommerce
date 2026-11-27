using Orbe.Application.Abstractions;
using Orbe.Modules.Sales.Contracts;
using Orbe.Modules.Sales.Domain;
using Orbe.SharedKernel.Results;
using Orbe.SharedKernel.Time;

namespace Orbe.Modules.Sales.Application;

internal sealed class OrderPaymentsService(IOrderRepository orders, IClock clock, ICurrentUser user) : IOrderPayments
{
    public async Task<OrderBalance?> GetBalanceAsync(Guid orderId, CancellationToken cancellationToken) =>
        await orders.GetAsync(orderId, cancellationToken) is { } o ? new OrderBalance(o.Id, o.Number, o.Status.ToString(), o.Total, o.Balance, o.CustomerName) : null;

    public async Task<Result> RegisterAsync(Guid orderId, string method, decimal amount, string reference, CancellationToken cancellationToken)
    {
        var order = await orders.GetAsync(orderId, cancellationToken);
        if (order is null)
        {
            return SalesErrors.NotFound;
        }

        if (order.Payments.Any(p => p.Reference == reference))
        {
            return Result.Success();
        }

        var result = order.AddPayment(Enum.TryParse<PaymentMethod>(method, true, out var m) ? m : PaymentMethod.Other, amount, null, reference, clock.UtcNow, user.UserId);
        if (result.IsFailure)
        {
            return result.Error;
        }

        await orders.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
