using Mawi.Application.Abstractions;
using Mawi.Modules.Identity.Application.Abstractions;
using Mawi.Modules.Identity.Contracts;

namespace Mawi.Modules.Identity.Infrastructure;

/// <summary>Token de 2 minutos, da mesma empresa e para a permissão pedida (ex.: desconto acima do limite no PDV).</summary>
internal sealed class SupervisorApprovals(ITokenIssuer tokens, ITenantContext tenant) : ISupervisorApprovals
{
    public SupervisorApproval? Verify(string? token, string permission)
    {
        if (string.IsNullOrWhiteSpace(token) || tokens.ValidateStepUpToken(token) is not { } claims)
        {
            return null;
        }

        return claims.TenantId == tenant.TenantId && string.Equals(claims.Permission, permission, StringComparison.Ordinal)
            ? new SupervisorApproval(claims.SupervisorUserId, claims.Permission)
            : null;
    }
}
