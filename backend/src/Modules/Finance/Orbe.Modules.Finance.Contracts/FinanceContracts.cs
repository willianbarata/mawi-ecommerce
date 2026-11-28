using Orbe.SharedKernel.Events;
using Orbe.SharedKernel.Results;

namespace Orbe.Modules.Finance.Contracts;

public static class FinanceModuleInfo
{
    public const string Code = "finance";
    public const string Schema = "finance";
}

public static class FinancePermissions
{
    public const string AccountsRead = "finance.accounts.read";
    public const string AccountsWrite = "finance.accounts.write";
    public const string ReceivablesRead = "finance.receivables.read";
    public const string ReceivablesWrite = "finance.receivables.write";
    public const string PayablesRead = "finance.payables.read";
    public const string PayablesWrite = "finance.payables.write";
    public const string ReportsRead = "finance.reports.read";
}

/// <summary>Chamadas síncronas do financeiro para vendas, estoque e testes.</summary>
public interface IFinanceService
{
    /// <summary>RN-FIN-01: Venda paga gera recebimento conciliado na conta financeira.</summary>
    Task<Result> RegisterSalePaymentAsync(
        Guid orderId,
        long orderNumber,
        Guid? customerId,
        string? customerName,
        string paymentMethod,
        decimal amount,
        DateTimeOffset paidAt,
        CancellationToken cancellationToken);

    /// <summary>RN-FIN-02: Venda a prazo/fiado (OnAccount) gera contas a receber.</summary>
    Task<Result> RegisterSaleOnAccountAsync(
        Guid orderId,
        long orderNumber,
        Guid? customerId,
        string? customerName,
        decimal amount,
        DateTimeOffset dueDate,
        CancellationToken cancellationToken);

    /// <summary>Entrada de compras no estoque gera conta a pagar.</summary>
    Task<Result> RegisterPurchasePayableAsync(
        Guid entryId,
        string? invoiceNumber,
        Guid? supplierId,
        decimal total,
        DateTimeOffset dueDate,
        CancellationToken cancellationToken);

    /// <summary>Cancelamento de venda cancela conta a receber vinculada ou estorna recebimento.</summary>
    Task<Result> CancelSaleAsync(Guid orderId, string reason, CancellationToken cancellationToken);

    /// <summary>CA-POS-04: diferença do fechamento do caixa (negativa = falta, "quebra de caixa"; positiva = sobra).</summary>
    Task<Result> RegisterCashDifferenceAsync(Guid sessionId, decimal difference, string description, DateTimeOffset at, CancellationToken cancellationToken);
}

public sealed record ReceivableCreatedIntegrationEvent(
    Guid TenantId,
    Guid ReceivableId,
    Guid? CustomerId,
    decimal Amount,
    DateOnly DueDate) : IntegrationEvent(TenantId);

public sealed record ReceivablePaidIntegrationEvent(
    Guid TenantId,
    Guid ReceivableId,
    decimal Amount,
    DateTimeOffset PaidAt) : IntegrationEvent(TenantId);

public sealed record PayableCreatedIntegrationEvent(
    Guid TenantId,
    Guid PayableId,
    Guid? SupplierId,
    decimal Amount,
    DateOnly DueDate) : IntegrationEvent(TenantId);

public sealed record PayablePaidIntegrationEvent(
    Guid TenantId,
    Guid PayableId,
    decimal Amount,
    DateTimeOffset PaidAt) : IntegrationEvent(TenantId);
