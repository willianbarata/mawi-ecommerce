using Mawi.Application;
using Mawi.Application.Abstractions;
using Mawi.Application.Events;
using Mawi.Modules.Finance.Contracts;
using Mawi.Modules.Finance.Domain;
using Mawi.Modules.Inventory.Contracts;
using Mawi.Modules.Payments.Contracts;
using Mawi.Modules.Sales.Contracts;
using Mawi.SharedKernel.Domain;
using Mawi.SharedKernel.Results;
using Mawi.SharedKernel.Time;

namespace Mawi.Modules.Finance.Application;

public sealed class FinanceService(
    IFinancialAccountRepository accountRepo,
    IFinancialTransactionRepository txRepo,
    IReceivableRepository receivableRepo,
    IPayableRepository payableRepo,
    ITenantContext tenant) : IFinanceService
{
    internal const string SalePaymentOrigin = "sale_payment";

    public Task<Result> RegisterSalePaymentAsync(
        Guid orderId,
        long orderNumber,
        Guid? customerId,
        string? customerName,
        string paymentMethod,
        decimal amount,
        DateTimeOffset paidAt,
        CancellationToken cancellationToken) =>
        DepositForOrderAsync(orderId, orderNumber, paymentMethod, paidAt, _ => Task.FromResult(amount), cancellationToken);

    /// <summary>
    /// Completa o recebimento do pedido até <paramref name="orderTotal"/>: lança só o que ainda não foi lançado para ele.
    /// Usado pelos eventos (pedido pago, Pix confirmado), que chegam depois de pagamentos já lançados direto pela venda —
    /// sem isso o mesmo dinheiro entrava duas vezes no saldo.
    /// </summary>
    internal Task<Result> CompleteOrderReceiptAsync(Guid orderId, long orderNumber, string paymentMethod, decimal orderTotal, DateTimeOffset paidAt, CancellationToken cancellationToken) =>
        DepositForOrderAsync(orderId, orderNumber, paymentMethod, paidAt,
            async ct => orderTotal - await txRepo.SumByOriginAsync(SalePaymentOrigin, orderId, ct), cancellationToken);

    private Task<Result> DepositForOrderAsync(
        Guid orderId,
        long orderNumber,
        string paymentMethod,
        DateTimeOffset paidAt,
        Func<CancellationToken, Task<decimal>> amountToPost,
        CancellationToken cancellationToken) =>
        // A conta recebe um lançamento por venda: vendas em lote e eventos do Outbox disputam a mesma linha (CA-POS-03).
        accountRepo.SaveWithRetryAsync(async ct =>
        {
            var amount = decimal.Round(await amountToPost(ct), 2, MidpointRounding.AwayFromZero);
            if (amount <= 0)
            {
                return Result.Success();
            }

            // Determinar o tipo de conta conforme a forma de pagamento (RN-FIN-01)
            var targetType = paymentMethod switch
            {
                "Cash" => FinancialAccountType.CashBox,
                "Pix" => FinancialAccountType.PspAccount,
                "CreditCard" or "DebitCard" => FinancialAccountType.BankAccount,
                _ => FinancialAccountType.CashBox,
            };

            var account = await EnsureAccountAsync(targetType, ct);
            var label = orderNumber > 0 ? $"#{orderNumber}" : orderId.ToString()[..8];
            var deposit = account.Deposit(amount, $"Recebimento venda {label} ({paymentMethod})", paidAt, categoryId: null, originType: SalePaymentOrigin, originId: orderId);
            if (!deposit.IsSuccess)
            {
                return deposit.Error;
            }

            txRepo.Add(deposit.Value);
            await accountRepo.SaveChangesAsync(ct);
            return Result.Success();
        }, cancellationToken);

    /// <summary>Conta do tipo pedido ou a padrão; sem nenhuma conta, cria a "Caixa Geral" do tenant.</summary>
    private async Task<FinancialAccount> EnsureAccountAsync(FinancialAccountType type, CancellationToken cancellationToken)
    {
        var account = await accountRepo.GetByTypeAsync(type, cancellationToken) ?? await accountRepo.GetDefaultAsync(cancellationToken);
        if (account is not null)
        {
            return account;
        }

        account = new FinancialAccount(tenant.RequireTenantId(), establishmentId: null, name: "Caixa Geral", type: FinancialAccountType.CashBox, initialBalance: 0, isDefault: true);
        accountRepo.Add(account);
        await accountRepo.SaveChangesAsync(cancellationToken);
        return account;
    }

    public Task<Result> RegisterCashDifferenceAsync(Guid sessionId, decimal difference, string description, DateTimeOffset at, CancellationToken cancellationToken)
    {
        if (difference == 0)
        {
            return Task.FromResult(Result.Success());
        }

        return accountRepo.SaveWithRetryAsync(async ct =>
        {
            var account = await EnsureAccountAsync(FinancialAccountType.CashBox, ct);
            var tx = difference < 0
                ? account.Withdraw(-difference, description, at, categoryId: null, originType: "cash_shortage", originId: sessionId)
                : account.Deposit(difference, description, at, categoryId: null, originType: "cash_overage", originId: sessionId);
            if (tx.IsFailure)
            {
                return tx.Error;
            }

            txRepo.Add(tx.Value);
            await accountRepo.SaveChangesAsync(ct);
            return Result.Success();
        }, cancellationToken);
    }

    public async Task<Result> RegisterSaleOnAccountAsync(
        Guid orderId,
        long orderNumber,
        Guid? customerId,
        string? customerName,
        decimal amount,
        DateTimeOffset dueDate,
        CancellationToken cancellationToken)
    {
        if (amount <= 0)
        {
            return Result.Success();
        }

        var existing = await receivableRepo.GetByOriginAsync("sale", orderId, cancellationToken);
        if (existing is not null)
        {
            return Result.Success();
        }

        var tenantId = tenant.RequireTenantId();
        var receivable = new Receivable(
            tenantId,
            establishmentId: null,
            description: $"Venda a prazo #{orderNumber}",
            amount: amount,
            dueDate: DateOnly.FromDateTime(dueDate.DateTime),
            customerId: customerId,
            customerName: customerName,
            categoryId: null,
            installmentNumber: 1,
            totalInstallments: 1,
            originType: "sale",
            originId: orderId);

        receivableRepo.Add(receivable);
        await receivableRepo.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }

    public async Task<Result> RegisterPurchasePayableAsync(
        Guid entryId,
        string? invoiceNumber,
        Guid? supplierId,
        decimal total,
        DateTimeOffset dueDate,
        CancellationToken cancellationToken)
    {
        if (total <= 0)
        {
            return Result.Success();
        }

        var existing = await payableRepo.GetByOriginAsync("purchase_entry", entryId, cancellationToken);
        if (existing is not null)
        {
            return Result.Success();
        }

        var tenantId = tenant.RequireTenantId();
        var description = !string.IsNullOrWhiteSpace(invoiceNumber)
            ? $"NF {invoiceNumber} (Entrada de compra)"
            : $"Entrada de compra #{entryId.ToString()[..8]}";

        var payable = new Payable(
            tenantId,
            establishmentId: null,
            description: description,
            amount: total,
            dueDate: DateOnly.FromDateTime(dueDate.DateTime),
            supplierId: supplierId,
            supplierName: null,
            categoryId: null,
            installmentNumber: 1,
            totalInstallments: 1,
            originType: "purchase_entry",
            originId: entryId);

        payableRepo.Add(payable);
        await payableRepo.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }

    /// <summary>F9-BE-08: fechamento de comissões vira conta a pagar ao profissional (uma por fechamento).</summary>
    public async Task<Result> RegisterCommissionPayableAsync(Guid closingId, string professionalName, decimal total, DateOnly from, DateOnly to, DateOnly dueDate, CancellationToken cancellationToken)
    {
        if (total <= 0 || await payableRepo.GetByOriginAsync("commission_closing", closingId, cancellationToken) is not null)
        {
            return Result.Success();
        }

        payableRepo.Add(new Payable(
            tenant.RequireTenantId(),
            establishmentId: null,
            description: $"Comissões de {professionalName} ({from:dd/MM} a {to:dd/MM})",
            amount: total,
            dueDate: dueDate,
            supplierName: professionalName,
            originType: "commission_closing",
            originId: closingId));
        await payableRepo.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<Result> CancelSaleAsync(Guid orderId, string reason, CancellationToken cancellationToken)
    {
        var receivable = await receivableRepo.GetByOriginAsync("sale", orderId, cancellationToken);
        if (receivable is not null && receivable.Status != ReceivableStatus.Canceled && receivable.Status != ReceivableStatus.Paid)
        {
            receivable.Cancel(reason);
            await receivableRepo.SaveChangesAsync(cancellationToken);
        }

        return Result.Success();
    }
}

// ---------- Outbox Integration Event Handlers ----------

internal sealed class OrderPaidIntegrationEventHandler(FinanceService finance, IClock clock) : IIntegrationEventHandler<OrderPaidIntegrationEvent>
{
    // Pedido pago sem pagamento lançado direto (ex.: marcado como pago no painel) recebe o total; com pagamentos lançados, só a diferença.
    public Task Handle(OrderPaidIntegrationEvent e, CancellationToken cancellationToken) =>
        finance.CompleteOrderReceiptAsync(e.OrderId, e.Number, "Order", e.Total, clock.UtcNow, cancellationToken);
}

internal sealed class PaymentConfirmedIntegrationEventHandler(FinanceService finance, IClock clock) : IIntegrationEventHandler<PaymentConfirmedIntegrationEvent>
{
    // Pix confirmado: o evento "pedido pago" que vem em seguida não lança de novo (e vice-versa).
    public Task Handle(PaymentConfirmedIntegrationEvent e, CancellationToken cancellationToken) =>
        finance.CompleteOrderReceiptAsync(e.OrderId, 0, e.Method, e.Amount, clock.UtcNow, cancellationToken);
}

internal sealed class OrderCanceledIntegrationEventHandler(IFinanceService finance) : IIntegrationEventHandler<OrderCanceledIntegrationEvent>
{
    public Task Handle(OrderCanceledIntegrationEvent e, CancellationToken cancellationToken) =>
        finance.CancelSaleAsync(e.OrderId, e.Reason, cancellationToken);
}

internal sealed class PurchaseEntryPostedIntegrationEventHandler(IFinanceService finance, IClock clock) : IIntegrationEventHandler<PurchaseEntryPostedIntegrationEvent>
{
    public Task Handle(PurchaseEntryPostedIntegrationEvent e, CancellationToken cancellationToken)
    {
        var dueDays = e.PaymentTermDays ?? 30;
        var dueDate = clock.UtcNow.AddDays(dueDays);
        return finance.RegisterPurchasePayableAsync(
            e.EntryId,
            e.InvoiceNumber,
            e.SupplierId,
            e.Total,
            dueDate,
            cancellationToken);
    }
}

internal sealed class CommissionsClosedIntegrationEventHandler(FinanceService finance) : IIntegrationEventHandler<Mawi.Modules.Scheduling.Contracts.CommissionsClosedIntegrationEvent>
{
    public Task Handle(Mawi.Modules.Scheduling.Contracts.CommissionsClosedIntegrationEvent e, CancellationToken cancellationToken) =>
        finance.RegisterCommissionPayableAsync(e.ClosingId, e.ProfessionalName, e.Total, e.From, e.To, e.DueDate, cancellationToken);
}
