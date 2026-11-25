using Orbe.Application.Abstractions;

namespace Orbe.Infrastructure.MultiTenancy;

/// <summary>Contexto de tenant por escopo (requisição, job ou mensagem do outbox).</summary>
public sealed class TenantContext : ITenantContext, ITenantContextSetter
{
    public Guid? TenantId { get; private set; }

    public Guid? EstablishmentId { get; private set; }

    public void SetTenant(Guid tenantId, Guid? establishmentId = null)
    {
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("TenantId inválido.", nameof(tenantId));
        }

        if (TenantId.HasValue && TenantId != tenantId)
        {
            // Trocar de tenant no meio de um escopo é sinal de bug grave de isolamento.
            throw new InvalidOperationException("O tenant do escopo atual já foi definido e não pode ser trocado.");
        }

        TenantId = tenantId;
        EstablishmentId = establishmentId;
    }

    public void Clear()
    {
        TenantId = null;
        EstablishmentId = null;
    }
}
