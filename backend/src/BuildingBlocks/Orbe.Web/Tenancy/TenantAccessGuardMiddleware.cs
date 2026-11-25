using Microsoft.AspNetCore.Http;
using Orbe.Application.Abstractions;
using Orbe.Web.Http;

namespace Orbe.Web.Tenancy;

/// <summary>
/// Aplica o status da conta (somente leitura, suspensa) a todas as rotas de negócio.
/// Rotas de autenticação, "me" e assinatura continuam liberadas para o cliente conseguir regularizar.
/// </summary>
public sealed class TenantAccessGuardMiddleware(RequestDelegate next)
{
    private static readonly string[] AlwaysAllowed = ["/api/v1/auth", "/api/v1/me", "/api/v1/platform", "/api/v1/console", "/health"];

    public async Task InvokeAsync(HttpContext context, ITenantContext tenant, IEnumerable<ITenantAccessGuard> guards)
    {
        if (tenant.TenantId is { } tenantId && !AlwaysAllowed.Any(p => context.Request.Path.StartsWithSegments(p)))
        {
            var isWrite = !HttpMethods.IsGet(context.Request.Method) && !HttpMethods.IsHead(context.Request.Method) && !HttpMethods.IsOptions(context.Request.Method);
            foreach (var guard in guards)
            {
                if (await guard.CheckAsync(tenantId, isWrite, context.RequestAborted) is { } error)
                {
                    await ResultExtensions.Problem(error).ExecuteAsync(context);
                    return;
                }
            }
        }

        await next(context);
    }
}
