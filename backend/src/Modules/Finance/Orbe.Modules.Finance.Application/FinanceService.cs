using Orbe.Application;
using Orbe.Application.Abstractions;
using Orbe.Application.Events;
using Orbe.Modules.Finance.Contracts;
using Orbe.Modules.Finance.Domain;
using Orbe.Modules.Inventory.Contracts;
using Orbe.Modules.Payments.Contracts;
using Orbe.Modules.Sales.Contracts;
using Orbe.SharedKernel.Domain;
using Orbe.SharedKernel.Results;
using Orbe.SharedKernel.Time;

namespace Orbe.Modules.Finance.Application;

public sealed class FinanceService(
    IFinancialAccountRepository accountRepo,
    IFinancialTransactionRepository txRepo,
    IReceivableRepository receivableRepo,
    IPayableRepository payableRepo,
    ITenantContext tenant) : IFinanceService
{
    public async Task<Result> RegisterSalePaymentAsync(
        Guid orderId,
        long orderNumber,
        Guid? customerId,
        string? customerName,
        string paymentMethod,
        decimal amount,
        DateTimeOffset paidAt,
        CancellationToken cancellationToken)
    {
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

        var account = await accountRepo.GetByTypeAsync(targetType, cancellationToken)
                      ?? await accountRepo.GetDefaultAsync(cancellationToken);

        if (account is null)
        {
            // Se nenhuma conta existir para o tenant, inicializa conta padrão "Caixa Geral"
            var tenantId = tenant.RequireTenantId();
            account = new FinancialAccount(
                tenantId,
                establishmentId: null,
                name: "Caixa Geral",
                type: FinancialAccountType.CashBox,
                initialBalance: 0,
                isDefault: true);

            accountRepo.Add(account);
            await accountRepo.SaveChangesAsync(cancellationToken);
        }

        var description = $"Recebimento venda #{orderNumber} ({paymentMethod})";
        var depositResult = account.Deposit(
            amount,
            description,
            paidAt,
            categoryId: null,
            originType: "sale_payment",
            originId: orderId);

        if (!depositResult.IsSuccess)
        {
            return depositResult.Error;
        }

        txRepo.Add(depositResult.Value);
        await accountRepo.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }

    public async Task<Result> RegisterCashDifferenceAsync(Guid sessionId, decimal difference, string description, DateTimeOffset at, CancellationToken cancellationToken)
    {
        if (difference == 0)
        {
            return Result.Success();
        }

        var account = await accountRepo.GetByTypeAsync(FinancialAccountType.CashBox, cancellationToken) ?? await accountRepo.GetDefaultAsync(cancellationToken);
        if (account is null)
        {
            account = new FinancialAccount(tenant.RequireTenantId(), establishmentId: null, name: "Caixa Geral", type: FinancialAccountType.CashBox, initialBalance: 0, isDefault: true);
            accountRepo.Add(account);
            await accountRepo.SaveChangesAsync(cancellationToken);
        }

        var tx = difference < 0
            ? account.Withdraw(-difference, description, at, categoryId: null, originType: "cash_shortage", originId: sessionId)
            : account.Deposit(difference, description, at, categoryId: null, originType: "cash_overage", originId: sessionId);
        if (tx.IsFailure)
        {
            return tx.Error;
        }

        txRepo.Add(tx.Value);
        await accountRepo.SaveChangesAsync(cancellationToken);
        return Result.Success();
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

internal sealed class OrderPaidIntegrationEventHandler(IFinanceService finance, IClock clock) : IIntegrationEventHandler<OrderPaidIntegrationEvent>
{
    public Task Handle(OrderPaidIntegrationEvent e, CancellationToken cancellationToken) =>
        finance.RegisterSalePaymentAsync(
            e.OrderId,
            e.Number,
            customerId: null,
            customerName: null,
            paymentMethod: "Order",
            amount: e.Total,
            paidAt: clock.UtcNow,
            cancellationToken);
}

internal sealed class PaymentConfirmedIntegrationEventHandler(IFinanceService finance, IClock clock) : IIntegrationEventHandler<PaymentConfirmedIntegrationEvent>
{
    public Task Handle(PaymentConfirmedIntegrationEvent e, CancellationToken cancellationToken) =>
        finance.RegisterSalePaymentAsync(
            e.OrderId,
            orderNumber: 0,
            customerId: null,
            customerName: null,
            paymentMethod: e.Method,
            amount: e.Amount,
            paidAt: clock.UtcNow,
            cancellationToken);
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
