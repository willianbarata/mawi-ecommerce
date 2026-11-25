using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Orbe.Application.Abstractions;

namespace Orbe.Web.Auth;

/// <summary>Usuário atual a partir das claims do JWT.</summary>
public sealed class CurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    private ClaimsPrincipal? Principal => accessor.HttpContext?.User;

    public Guid? UserId =>
        Guid.TryParse(Principal?.FindFirstValue(OrbeClaims.UserId) ?? Principal?.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
            ? id
            : null;

    public bool HasPermission(string permission) =>
        Principal?.Claims.Any(c => c.Type == OrbeClaims.Permission && (c.Value == permission || c.Value == OrbeClaims.AllPermissions)) == true;
}
