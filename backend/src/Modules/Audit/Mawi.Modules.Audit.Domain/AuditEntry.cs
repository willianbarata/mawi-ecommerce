using Mawi.SharedKernel.Domain;

namespace Mawi.Modules.Audit.Domain;

/// <summary>Registro imutável de auditoria (somente inserção — UPDATE/DELETE revogados no banco).</summary>
public sealed class AuditEntry : AggregateRoot<Guid>
{
    private AuditEntry()
    {
    }

    public AuditEntry(Guid tenantId, DateTimeOffset occurredAt, Guid? userId, string action, string entityType, string? entityId, string summary, string? data, string? ipAddress)
        : base(Ids.New(), tenantId)
    {
        OccurredAt = occurredAt;
        UserId = userId;
        Action = action;
        EntityType = entityType;
        EntityId = entityId;
        Summary = summary.Length > 500 ? summary[..500] : summary;
        Data = data;
        IpAddress = ipAddress;
    }

    public DateTimeOffset OccurredAt { get; private set; }

    public Guid? UserId { get; private set; }

    public string Action { get; private set; } = string.Empty;

    public string EntityType { get; private set; } = string.Empty;

    public string? EntityId { get; private set; }

    public string Summary { get; private set; } = string.Empty;

    /// <summary>Dados adicionais (antes/depois) em JSON — nunca senhas, PINs ou documentos completos.</summary>
    public string? Data { get; private set; }

    public string? IpAddress { get; private set; }
}
