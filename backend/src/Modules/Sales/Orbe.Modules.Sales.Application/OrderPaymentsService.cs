using Orbe.Application.Abstractions;
using Orbe.Modules.Finance.Contracts;
using Orbe.Modules.Sales.Contracts;
using Orbe.Modules.Sales.Domain;
using Orbe.SharedKernel.Results;
using Orbe.SharedKernel.Time;

namespace Orbe.Modules.Sales.Application;

internal sealed class OrderPaymentsService(IOrderRepository orders, IStoreCreditRepository storeCredits, IClock clock, ICurrentUser user, IFinanceService? finance = null) : IOrderPayments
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

        var payMethod = Enum.TryParse<PaymentMethod>(method, true, out var m) ? m : PaymentMethod.Other;
        if (payMethod == PaymentMethod.StoreCredit)
        {
            if (order.CustomerId is null)
            {
                return SalesErrors.StoreCreditNeedsCustomer;
            }

            var credit = await storeCredits.GetByCustomerIdForUpdateAsync(order.CustomerId.Value, cancellationToken);
            if (credit is null || credit.Balance < amount)
            {
                return SalesErrors.InsufficientStoreCredit(credit?.Balance ?? 0m);
            }

            var debit = credit.Debit(amount, order.Id, $"Pagamento do pedido #{order.Number}", clock.UtcNow);
            if (debit.IsFailure)
            {
                return debit.Error;
            }

            await storeCredits.SaveChangesAsync(cancellationToken);
        }

        var result = order.AddPayment(payMethod, amount, null, reference, clock.UtcNow, user.UserId);
        if (result.IsFailure)
        {
            return result.Error;
        }

        if (payMethod == PaymentMethod.OnAccount)
        {
            await (finance?.RegisterSaleOnAccountAsync(order.Id, order.Number ?? 0, order.CustomerId, order.CustomerName, amount, clock.UtcNow.AddDays(30), cancellationToken) ?? Task.CompletedTask);
        }
        else
        {
            await (finance?.RegisterSalePaymentAsync(order.Id, order.Number ?? 0, order.CustomerId, order.CustomerName, method, amount, clock.UtcNow, cancellationToken) ?? Task.CompletedTask);
        }

        await orders.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
