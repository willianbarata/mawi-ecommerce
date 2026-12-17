using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Mawi.Application.Abstractions;
using Mawi.SharedKernel.Results;
using Mawi.Web.Http;

namespace Mawi.Web.Modules;

public sealed record RequiredModuleMetadata(string ModuleCode);

/// <summary>Bloqueia endpoints de módulos não contratados com o código <c>module_not_enabled</c>.</summary>
public static class ModuleGateExtensions
{
    public static TBuilder RequireModule<TBuilder>(this TBuilder builder, string moduleCode)
        where TBuilder : IEndpointConventionBuilder
    {
        builder.WithMetadata(new RequiredModuleMetadata(moduleCode));
        builder.AddEndpointFilter(async (context, next) =>
        {
            var access = context.HttpContext.RequestServices.GetRequiredService<IModuleAccess>();
            if (!await access.IsEnabledAsync(moduleCode, context.HttpContext.RequestAborted))
            {
                return ResultExtensions.Problem(Error.Forbidden("module_not_enabled", $"O módulo '{moduleCode}' não está ativo para esta conta."));
            }

            return await next(context);
        });
        return builder;
    }
}

/// <summary>Implementação provisória até o módulo Platform (F1): todos os módulos liberados.</summary>
public sealed class AllModulesEnabled : IModuleAccess
{
    public Task<bool> IsEnabledAsync(string moduleCode, CancellationToken cancellationToken = default) => Task.FromResult(true);

    public Task<IReadOnlyCollection<string>> GetEnabledAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyCollection<string>>(["*"]);
}

/// <summary>Diretório provisório até o módulo Platform: sem nomes.</summary>
public sealed class EmptyTenantDirectory : ITenantDirectory
{
    public Task<IReadOnlyDictionary<Guid, string>> GetNamesAsync(IEnumerable<Guid> tenantIds, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyDictionary<Guid, string>>(new Dictionary<Guid, string>());
}
