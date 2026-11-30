using Microsoft.AspNetCore.Http;
using Orbe.Application.Abstractions;
using Orbe.Web.Auth;

namespace Orbe.Web.Tenancy;

/// <summary>
/// Resolve o tenant da requisição (docs/10-arquitetura.md §6.2):
/// 1) usuário autenticado → claim <c>tenant_id</c> do JWT (+ cabeçalho X-Establishment-Id);
/// 2) rotas públicas (/api/v1/public/...) → host via <see cref="ITenantHostResolver"/>.
/// Nunca aceita o tenant informado livremente pelo cliente.
/// </summary>
public sealed class TenantResolutionMiddleware(RequestDelegate next)
{
    public const string EstablishmentHeader = "X-Establishment-Id";
    public const string PublicPrefix = "/api/v1/public";

    public async Task InvokeAsync(HttpContext context, ITenantContextSetter setter, ITenantHostResolver hostResolver)
    {
        var user = context.User;
        if (user.Identity?.IsAuthenticated == true)
        {
            if (Guid.TryParse(user.FindFirst(OrbeClaims.TenantId)?.Value, out var tenantId))
            {
                setter.SetTenant(tenantId);
                // A unidade vem do cliente: só vale se for desta empresa; senão a requisição segue sem unidade.
                if (Guid.TryParse(context.Request.Headers[EstablishmentHeader], out var e)
                    && context.RequestServices.GetService(typeof(IEstablishmentValidator)) is IEstablishmentValidator validator
                    && await validator.BelongsToTenantAsync(tenantId, e, context.RequestAborted))
                {
                    setter.SetTenant(tenantId, e);
                }
            }
        }
        else if (context.Request.Path.StartsWithSegments(PublicPrefix))
        {
            // Atrás de proxy/CDN (Cloudflare, Caddy) o domínio da loja chega em X-Forwarded-Host.
            // O Host também vem do cliente: considerar o cabeçalho não muda o nível de confiança.
            var forwarded = context.Request.Headers["X-Forwarded-Host"].ToString().Split(',')[0].Trim();
            var host = string.IsNullOrEmpty(forwarded) ? context.Request.Host.Host : forwarded.Split(':')[0];
            var tenantId = await hostResolver.ResolveAsync(host, context.RequestAborted);
            if (tenantId.HasValue)
            {
                setter.SetTenant(tenantId.Value);
            }
        }

        await next(context);
    }
}

/// <summary>Resolvedor provisório até o módulo Platform (F1): nenhum host público configurado.</summary>
public sealed class NoTenantHostResolver : ITenantHostResolver
{
    public Task<Guid?> ResolveAsync(string host, CancellationToken cancellationToken = default) => Task.FromResult<Guid?>(null);
}
