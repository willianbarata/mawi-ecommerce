using Mawi.SharedKernel.Events;
using Mawi.SharedKernel.Results;

namespace Mawi.Modules.Identity.Contracts;

public static class IdentityModuleInfo
{
    public const string Code = "identity";
    public const string Schema = "identity";
}

/// <summary>Permissões do módulo (formato &lt;modulo&gt;.&lt;recurso&gt;.&lt;acao&gt; — docs/20 §20.2).</summary>
public static class IdentityPermissions
{
    public const string UsersRead = "identity.users.read";
    public const string UsersWrite = "identity.users.write";
    public const string RolesRead = "identity.roles.read";
    public const string RolesWrite = "identity.roles.write";
}

/// <summary>Códigos dos papéis padrão criados para todo tenant.</summary>
public static class SystemRoles
{
    public const string Owner = "owner";
    public const string Manager = "manager";
    public const string Cashier = "cashier";
    public const string Attendant = "attendant";
    public const string Waiter = "waiter";
    public const string Kitchen = "kitchen";
    public const string Professional = "professional";
    public const string Technician = "technician";
    public const string Courier = "courier";
    public const string Finance = "finance";
    public const string Accountant = "accountant";
}

/// <summary>API pública síncrona do módulo, usada por outros módulos (ex.: cadastro do Platform).</summary>
public interface IIdentityModule
{
    /// <summary>
    /// Cria (ou reaproveita) o usuário e o vincula como proprietário do tenant, criando os papéis padrão.
    /// Deve ser chamado com o tenant já definido no contexto.
    /// </summary>
    Task<Result<Guid>> CreateOwnerAsync(string name, string? email, string? phone, string password, CancellationToken cancellationToken);
}

public sealed record UserJoinedTenantIntegrationEvent(Guid TenantId, Guid UserId, string Name, bool IsOwner) : IntegrationEvent(TenantId);

public sealed record SupervisorApproval(Guid SupervisorUserId, string Permission);

/// <summary>Confere o token de autorização do supervisor (PIN — RN-IAM-04) emitido por POST /identity/step-up.</summary>
public interface ISupervisorApprovals
{
    SupervisorApproval? Verify(string? token, string permission);
}
