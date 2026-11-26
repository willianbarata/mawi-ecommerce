using Orbe.Modules.Identity.Domain.Access;
using Orbe.Modules.Identity.Domain.Users;

namespace Orbe.Modules.Identity.Application.Abstractions;

/// <summary>Persistência do módulo (implementada com EF na Infrastructure).</summary>
public interface IIdentityRepository
{
    // Usuários (globais)
    Task<User?> FindUserByLoginAsync(string? email, string? phone, CancellationToken cancellationToken);

    Task<User?> GetUserAsync(UserId id, CancellationToken cancellationToken);

    Task<IReadOnlyDictionary<UserId, User>> GetUsersAsync(IEnumerable<UserId> ids, CancellationToken cancellationToken);

    void AddUser(User user);

    Task<IReadOnlyList<UserTenant>> GetUserTenantsAsync(UserId userId, CancellationToken cancellationToken);

    void AddUserTenant(UserTenant link);

    // Acesso (no tenant atual)
    Task<Membership?> GetMembershipByUserAsync(UserId userId, CancellationToken cancellationToken);

    Task<Membership?> GetMembershipAsync(MembershipId id, CancellationToken cancellationToken);

    Task<IReadOnlyList<Membership>> GetMembershipsAsync(CancellationToken cancellationToken);

    void AddMembership(Membership membership);

    Task<IReadOnlyList<Role>> GetRolesAsync(CancellationToken cancellationToken);

    Task<Role?> GetRoleAsync(RoleId id, CancellationToken cancellationToken);

    void AddRole(Role role);

    void RemoveRole(Role role);

    Task<bool> RoleInUseAsync(RoleId id, CancellationToken cancellationToken);

    // Sessões
    Task<RefreshToken?> GetRefreshTokenAsync(string tokenHash, CancellationToken cancellationToken);

    Task RevokeFamilyAsync(Guid familyId, DateTimeOffset now, CancellationToken cancellationToken);

    void AddRefreshToken(RefreshToken token);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

public interface IPasswordHasher
{
    string Hash(string secret);

    bool Verify(string hash, string secret);
}

public sealed record IssuedAccessToken(string Token, DateTimeOffset ExpiresAt);

public sealed record StepUpClaims(Guid SupervisorUserId, string Permission, Guid TenantId);

/// <summary>Emissão de tokens (JWT de acesso, refresh opaco e token de autorização de supervisor).</summary>
public interface ITokenIssuer
{
    IssuedAccessToken IssueAccessToken(UserId userId, string name, Guid tenantId, IReadOnlyCollection<string> permissions, bool mfaVerified = false);

    /// <summary>Token opaco aleatório e seu hash (somente o hash é guardado).</summary>
    (string Token, string Hash) NewRefreshToken();

    string HashRefreshToken(string token);

    TimeSpan RefreshTokenLifetime { get; }

    /// <summary>Autorização de supervisor de curta duração (RN-IAM-04).</summary>
    IssuedAccessToken IssueStepUpToken(UserId supervisorId, Guid tenantId, string permission);

    StepUpClaims? ValidateStepUpToken(string token);
}
