using Mawi.SharedKernel.Events;

namespace Mawi.Modules.Fiscal.Contracts;

public static class FiscalModuleInfo
{
    public const string Code = "fiscal";
    public const string Schema = "fiscal";
}

/// <summary>Permissões fiscais (o papel Contador já tem fiscal.documents.read e fiscal.exports.read).</summary>
public static class FiscalPermissions
{
    public const string ConfigManage = "fiscal.config.manage";
    public const string RulesManage = "fiscal.rules.manage";
    public const string DocumentsRead = "fiscal.documents.read";
    public const string DocumentsIssue = "fiscal.documents.issue";
    public const string DocumentsCancel = "fiscal.documents.cancel";
    public const string ExportsRead = "fiscal.exports.read";
}

/// <summary>Nota enfileirada para envio ao provedor (emissão assíncrona — RN-FIS-01). Consumido pelo próprio módulo.</summary>
public sealed record FiscalDocumentQueuedIntegrationEvent(Guid TenantId, Guid DocumentId) : IntegrationEvent(TenantId);

public sealed record InvoiceAuthorizedIntegrationEvent(Guid TenantId, Guid DocumentId, Guid? OrderId, string Type, long Number, string AccessKey) : IntegrationEvent(TenantId);

public sealed record InvoiceRejectedIntegrationEvent(Guid TenantId, Guid DocumentId, Guid? OrderId, string Type, string Code, string Message) : IntegrationEvent(TenantId);

public sealed record InvoiceCanceledIntegrationEvent(Guid TenantId, Guid DocumentId, Guid? OrderId, string Type) : IntegrationEvent(TenantId);

public sealed record IssuedInvoiceSummary(Guid DocumentId, string Type, string Status, long Number, int Series, string AccessKey, string? RejectionMessage);

/// <summary>Usado pelo PDV (F7) e pela OS (F10): emitir as notas da venda e consultar a situação para imprimir o DANFE.</summary>
public interface IFiscalService
{
    /// <param name="fullInvoice">Produtos em NF-e (modelo 55) em vez de NFC-e; serviços sempre em NFS-e (RN-FIS-03).</param>
    Task<SharedKernel.Results.Result<IReadOnlyList<IssuedInvoiceSummary>>> IssueForOrderAsync(Guid orderId, string? recipientDocument, CancellationToken cancellationToken, bool fullInvoice = false);

    Task<IReadOnlyList<IssuedInvoiceSummary>> GetForOrderAsync(Guid orderId, CancellationToken cancellationToken);
}
