using Mawi.Application.Abstractions;
using Mawi.Application.Messaging;
using Mawi.Modules.Sales.Contracts;
using Mawi.Modules.Sales.Domain;
using Mawi.SharedKernel.Results;
using Mawi.SharedKernel.Time;

namespace Mawi.Modules.Sales.Application;

/// <summary>
/// Venda do PDV reaproveitando as regras do pedido: rascunho com preço do catálogo/motor (RN-SAL-01) → desconto
/// (acima do limite só com autorização do supervisor — RN-SAL-02) → pagamentos conferidos com o total do servidor
/// (RN-POS-02/03) → número → pagamentos → concluído.
/// </summary>
internal sealed class SalesPosService(IDispatcher dispatcher, IOrderRepository repository, ICurrentUser user, IClock clock) : ISalesPosService
{
    public static readonly Error PaymentMismatch = Error.Validation("pos.payment_mismatch", "Os pagamentos não fecham o total da venda.");
    public static readonly Error ChangeOnlyCash = Error.Validation("pos.change_only_cash", "Troco só no pagamento em dinheiro, com valor recebido maior ou igual ao valor em dinheiro.");

    public async Task<Result<PosSaleResult>> CreateSaleAsync(PosSaleRequest r, CancellationToken cancellationToken)
    {
        var draft = await dispatcher.Send(new SaveOrderCommand(null, nameof(SalesChannel.Pos), nameof(ServiceType.Counter),
            r.Lines.Select(l => new OrderLineRequest(l.ItemId, l.VariantId, l.Quantity, l.Notes)).ToList(), r.CustomerId, r.CustomerName), cancellationToken);
        if (draft.IsFailure)
        {
            return draft.Error;
        }

        var order = await repository.GetAsync(draft.Value.Id, cancellationToken);
        if (order is null)
        {
            return SalesErrors.NotFound;
        }

        if (r.DiscountAmount is > 0 || r.DiscountPercent is > 0)
        {
            var discounted = order.ApplyDiscount(r.DiscountAmount, r.DiscountPercent, r.DiscountReason, r.SupervisorApproved || user.HasPermission(SalesPermissions.OrdersSupervise));
            if (discounted.IsFailure)
            {
                await DiscardAsync(order, cancellationToken);
                return discounted.Error;
            }
        }

        // RN-POS-02/03: pagamentos fecham o total calculado aqui (fiado pode ficar com saldo).
        var payments = r.Payments ?? [];
        var methods = new List<PaymentMethod>();
        foreach (var p in payments)
        {
            if (!Enum.TryParse<PaymentMethod>(p.Method, true, out var m) || p.Amount <= 0)
            {
                await DiscardAsync(order, cancellationToken);
                return PaymentMismatch;
            }

            if (p.Received is { } received && (m != PaymentMethod.Cash || received < p.Amount))
            {
                await DiscardAsync(order, cancellationToken);
                return ChangeOnlyCash;
            }

            methods.Add(m);
        }

        var paid = payments.Sum(p => p.Amount);
        var onAccount = methods.Contains(PaymentMethod.OnAccount);
        if (paid > order.Total || (!onAccount && paid != order.Total))
        {
            await DiscardAsync(order, cancellationToken);
            return Error.Validation(PaymentMismatch.Code, $"{PaymentMismatch.Message} Total: {order.Total:0.00}; pagamentos: {paid:0.00}.");
        }

        await repository.SaveChangesAsync(cancellationToken);
        var placed = await dispatcher.Send(new PlaceOrderCommand(order.Id), cancellationToken);
        if (placed.IsFailure)
        {
            return placed.Error;
        }

        foreach (var p in payments)
        {
            var added = await dispatcher.Send(new AddOrderPaymentCommand(order.Id, p.Method, p.Amount, p.Received, p.Reference), cancellationToken);
            if (added.IsFailure)
            {
                return added.Error;
            }
        }

        var completed = await dispatcher.Send(new ChangeOrderStatusCommand(order.Id, nameof(OrderStatus.Completed), "Venda no PDV"), cancellationToken);
        if (completed.IsFailure)
        {
            return completed.Error;
        }

        var change = payments.Where(p => p.Received is not null).Sum(p => p.Received!.Value - p.Amount);
        return new PosSaleResult(order.Id, completed.Value.Number ?? 0, completed.Value.Total, change, methods.Select(m => m.ToString()).Distinct().ToList());
    }

    public async Task<Result> CancelSaleAsync(Guid orderId, string reason, bool supervisor, CancellationToken cancellationToken)
    {
        var order = await repository.GetAsync(orderId, cancellationToken);
        if (order is null || order.Channel != SalesChannel.Pos)
        {
            return SalesErrors.NotFound;
        }

        var result = await dispatcher.Send(new CancelOrderCommand(orderId, reason), cancellationToken);
        return result.IsFailure ? result.Error : Result.Success();
    }

    private async Task DiscardAsync(Order order, CancellationToken cancellationToken)
    {
        order.Cancel("Venda do PDV não finalizada", clock.UtcNow, user.UserId, true);
        await repository.SaveChangesAsync(cancellationToken);
    }
}
