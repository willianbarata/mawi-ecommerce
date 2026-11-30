namespace Orbe.Application.Abstractions;

/// <summary>
/// Tenant da requisição atual. Resolvido por JWT, host, token público ou webhook
/// (docs/10-arquitetura.md §6.2). Obrigatório para qualquer acesso a dados de negócio.
/// </summary>
public interface ITenantContext
{
    Guid? TenantId { get; }

    Guid? EstablishmentId { get; }

    bool HasTenant => TenantId.HasValue;

    /// <summary>Retorna o tenant ou lança se não houver (erro de programação).</summary>
    Guid RequireTenantId() =>
        TenantId ?? throw new InvalidOperationException("Operação requer um tenant no contexto.");
}

/// <summary>Contexto mutável usado pela infraestrutura para definir o tenant (middleware, jobs, testes).</summary>
public interface ITenantContextSetter
{
    void SetTenant(Guid tenantId, Guid? establishmentId = null);

    void Clear();
}

/// <summary>Confere se a unidade (cabeçalho X-Establishment-Id) é da empresa já definida no contexto.</summary>
public interface IEstablishmentValidator
{
    Task<bool> BelongsToTenantAsync(Guid tenantId, Guid establishmentId, CancellationToken cancellationToken);
}

/// <summary>Usuário autenticado da requisição atual.</summary>
public interface ICurrentUser
{
    Guid? UserId { get; }

    bool IsAuthenticated => UserId.HasValue;

    bool HasPermission(string permission);
}
