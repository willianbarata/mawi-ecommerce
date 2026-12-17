using Mawi.Modules.Identity.Domain.Users;
using Mawi.SharedKernel.Domain;
using Mawi.SharedKernel.Results;

namespace Mawi.Modules.Identity.Domain.Access;

public readonly record struct RoleId(Guid Value)
{
    public static RoleId New() => new(Ids.New());

    public override string ToString() => Value.ToString();
}

public readonly record struct MembershipId(Guid Value)
{
    public static MembershipId New() => new(Ids.New());

    public override string ToString() => Value.ToString();
}

/// <summary>Papel com lista de permissões, por tenant. Papéis de sistema têm código e não podem ser excluídos.</summary>
public sealed class Role : AggregateRoot<RoleId>
{
    private List<string> _permissions = [];

    private Role()
    {
    }

    private Role(RoleId id, Guid tenantId, string name, string? systemCode, IEnumerable<string> permissions)
        : base(id, tenantId)
    {
        Name = name;
        SystemCode = systemCode;
        _permissions = Normalize(permissions);
    }

    public string Name { get; private set; } = string.Empty;

    /// <summary>Código de papel padrão (owner, cashier...). Nulo em papéis personalizados.</summary>
    public string? SystemCode { get; private set; }

    public bool IsSystem => SystemCode is not null;

    public IReadOnlyList<string> Permissions => _permissions;

    public static Result<Role> Create(Guid tenantId, string name, IEnumerable<string> permissions, string? systemCode = null)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 60)
        {
            return RoleErrors.InvalidName;
        }

        var normalized = Normalize(permissions);
        if (normalized.Any(p => !PermissionFormat.IsValid(p)))
        {
            return RoleErrors.InvalidPermission;
        }

        return new Role(RoleId.New(), tenantId, name.Trim(), systemCode, normalized);
    }

    public Result Update(string name, IEnumerable<string> permissions)
    {
        if (SystemCode == "owner")
        {
            return RoleErrors.OwnerImmutable;
        }

        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 60)
        {
            return RoleErrors.InvalidName;
        }

        var normalized = Normalize(permissions);
        if (normalized.Any(p => !PermissionFormat.IsValid(p)))
        {
            return RoleErrors.InvalidPermission;
        }

        Name = name.Trim();
        _permissions = normalized;
        return Result.Success();
    }

    private static List<string> Normalize(IEnumerable<string> permissions) =>
        permissions.Select(p => p.Trim().ToLowerInvariant()).Where(p => p.Length > 0).Distinct().Order(StringComparer.Ordinal).ToList();
}

public static class PermissionFormat
{
    public const string All = "*";

    /// <summary>"*", "modulo.*", "modulo.recurso.*" ou "modulo.recurso.acao".</summary>
    public static bool IsValid(string permission) =>
        permission == All || System.Text.RegularExpressions.Regex.IsMatch(permission, "^[a-z][a-z0-9_-]*(\\.([a-z][a-z0-9_-]*|\\*)){1,2}$");

    /// <summary>Verifica se o conjunto concedido cobre a permissão pedida (com curingas).</summary>
    public static bool Grants(IEnumerable<string> granted, string required)
    {
        foreach (var g in granted)
        {
            if (g == All || g == required)
            {
                return true;
            }

            if (g.EndsWith(".*", StringComparison.Ordinal) && required.StartsWith(g[..^1], StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}

public enum MembershipStatus
{
    Active = 0,
    Suspended = 1,
}

/// <summary>Vínculo de um usuário com um tenant: papéis, unidades permitidas e PIN de operador.</summary>
public sealed class Membership : AggregateRoot<MembershipId>
{
    public const int PinMaxAttempts = 5;

    private List<Guid> _roleIds = [];
    private List<Guid> _establishmentIds = [];

    private Membership()
    {
    }

    private Membership(MembershipId id, Guid tenantId, UserId userId, string displayName, bool isOwner, IEnumerable<RoleId> roles)
        : base(id, tenantId)
    {
        UserId = userId;
        DisplayName = displayName;
        IsOwner = isOwner;
        Status = MembershipStatus.Active;
        _roleIds = roles.Select(r => r.Value).Distinct().ToList();
    }

    public UserId UserId { get; private set; }

    /// <summary>Nome exibido na equipe (cópia do nome do usuário no momento do convite).</summary>
    public string DisplayName { get; private set; } = string.Empty;

    public bool IsOwner { get; private set; }

    public MembershipStatus Status { get; private set; }

    public IReadOnlyList<Guid> RoleIds => _roleIds;

    /// <summary>Vazio = acesso a todas as unidades.</summary>
    public IReadOnlyList<Guid> EstablishmentIds => _establishmentIds;

    /// <summary>Hash do PIN de 4–6 dígitos (troca rápida de operador e autorização de supervisor — RN-IAM-03/04).</summary>
    public string? PinHash { get; private set; }

    public int PinFailedAttempts { get; private set; }

    public static Membership Create(Guid tenantId, UserId userId, string displayName, bool isOwner, IEnumerable<RoleId> roles) =>
        new(MembershipId.New(), tenantId, userId, displayName, isOwner, roles);

    public void SetRoles(IEnumerable<RoleId> roles) => _roleIds = roles.Select(r => r.Value).Distinct().ToList();

    public void SetEstablishments(IEnumerable<Guid> establishments) => _establishmentIds = establishments.Distinct().ToList();

    public void SetPin(string pinHash)
    {
        PinHash = pinHash;
        PinFailedAttempts = 0;
    }

    public bool IsPinBlocked => PinFailedAttempts >= PinMaxAttempts;

    public void RegisterPinFailure() => PinFailedAttempts++;

    public void RegisterPinSuccess() => PinFailedAttempts = 0;

    public void Suspend() => Status = MembershipStatus.Suspended;

    public void Activate() => Status = MembershipStatus.Active;

    public static bool IsValidPin(string? pin) => pin is { Length: >= 4 and <= 6 } && pin.All(char.IsAsciiDigit);
}

public static class RoleErrors
{
    public static readonly Error InvalidName = Error.Validation("identity.role.invalid_name", "Informe o nome do papel (até 60 caracteres).");
    public static readonly Error InvalidPermission = Error.Validation("identity.role.invalid_permission", "Permissão em formato inválido.");
    public static readonly Error OwnerImmutable = Error.Conflict("identity.role.owner_immutable", "O papel Proprietário não pode ser alterado.");
    public static readonly Error SystemRole = Error.Conflict("identity.role.system_role", "Papéis padrão não podem ser excluídos.");
    public static readonly Error NotFound = Error.NotFound("identity.role.not_found", "Papel não encontrado.");
    public static readonly Error InUse = Error.Conflict("identity.role.in_use", "Este papel está atribuído a membros da equipe.");
    public static readonly Error InvalidPin = Error.Validation("identity.pin.invalid", "O PIN deve ter de 4 a 6 dígitos.");
    public static readonly Error PinRejected = Error.Forbidden("identity.pin.rejected", "PIN incorreto ou sem permissão para esta ação.");
}
