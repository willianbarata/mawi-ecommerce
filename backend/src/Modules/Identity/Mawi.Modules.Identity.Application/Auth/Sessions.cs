using Microsoft.Extensions.DependencyInjection;
using Mawi.Application.Abstractions;
using Mawi.Modules.Audit.Contracts;
using Mawi.Modules.Identity.Application.Abstractions;
using Mawi.Modules.Identity.Domain.Access;
using Mawi.Modules.Identity.Domain.Users;
using Mawi.SharedKernel.Results;
using Mawi.SharedKernel.Time;

namespace Mawi.Modules.Identity.Application.Auth;

public sealed record TenantOption(Guid TenantId, string? Name);

public sealed record SessionResult(
    string AccessToken,
    DateTimeOffset AccessTokenExpiresAt,
    string RefreshToken,
    Guid UserId,
    string UserName,
    Guid TenantId,
    IReadOnlyList<TenantOption> Tenants);

/// <summary>
/// Emite a sessão (access + refresh) de um usuário em um tenant. Roda em um escopo de DI próprio,
/// com o tenant de destino no contexto, para que filtro global e RLS valham na leitura de
/// vínculo e papéis — inclusive na troca de empresa, quando o escopo atual já tem outro tenant.
/// </summary>
public sealed class SessionIssuer(IServiceScopeFactory scopeFactory)
{
    public async Task<Result<SessionResult>> IssueAsync(UserId userId, Guid tenantId, Guid? familyId, string? device, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<ITenantContextSetter>().SetTenant(tenantId);

        var repository = services.GetRequiredService<IIdentityRepository>();
        var tokens = services.GetRequiredService<ITokenIssuer>();
        var clock = services.GetRequiredService<IClock>();
        var directory = services.GetRequiredService<ITenantDirectory>();
        var now = clock.UtcNow;

        var user = await repository.GetUserAsync(userId, cancellationToken);
        if (user is null || user.Status != UserStatus.Active)
        {
            return UserErrors.Disabled;
        }

        var links = await repository.GetUserTenantsAsync(userId, cancellationToken);
        var link = links.FirstOrDefault(l => l.TenantId == tenantId);
        if (link is null)
        {
            return UserErrors.TenantNotAllowed;
        }

        var membership = await repository.GetMembershipByUserAsync(userId, cancellationToken);
        if (membership is null || membership.Status != MembershipStatus.Active)
        {
            return UserErrors.TenantNotAllowed;
        }

        var permissions = await PermissionResolver.ResolveAsync(repository, membership, cancellationToken);
        var access = tokens.IssueAccessToken(userId, user.Name, tenantId, permissions, user.MfaEnabled);
        var (refresh, hash) = tokens.NewRefreshToken();
        repository.AddRefreshToken(new RefreshToken(userId, tenantId, hash, familyId ?? Guid.CreateVersion7(), now, tokens.RefreshTokenLifetime, device));
        link.Touch(now);
        await repository.SaveChangesAsync(cancellationToken);
        await services.GetRequiredService<IAuditLog>().RecordAsync(AuditActions.Login, "user", userId.Value.ToString(), $"Sessão iniciada por {user.Name}", new { device }, cancellationToken);

        var names = await directory.GetNamesAsync(links.Select(l => l.TenantId), cancellationToken);
        var options = links
            .OrderByDescending(l => l.LastUsedAt ?? l.JoinedAt)
            .Select(l => new TenantOption(l.TenantId, names.GetValueOrDefault(l.TenantId)))
            .ToList();

        return new SessionResult(access.Token, access.ExpiresAt, refresh, userId.Value, user.Name, tenantId, options);
    }
}

public static class PermissionResolver
{
    /// <summary>Proprietário tem "*"; demais: união das permissões dos papéis.</summary>
    public static async Task<IReadOnlyCollection<string>> ResolveAsync(IIdentityRepository repository, Membership membership, CancellationToken cancellationToken)
    {
        if (membership.IsOwner)
        {
            return [PermissionFormat.All];
        }

        var roles = await repository.GetRolesAsync(cancellationToken);
        return roles
            .Where(r => membership.RoleIds.Contains(r.Id.Value))
            .SelectMany(r => r.Permissions)
            .Distinct()
            .Order(StringComparer.Ordinal)
            .ToList();
    }
}
