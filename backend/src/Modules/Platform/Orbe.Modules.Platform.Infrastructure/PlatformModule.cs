using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Orbe.Application;
using Orbe.Application.Abstractions;
using Orbe.Application.Messaging;
using Orbe.Application.Pagination;
using Orbe.Infrastructure.Outbox;
using Orbe.Infrastructure.Persistence;
using Orbe.Modules.Platform.Application.Tenants;
using Orbe.Modules.Platform.Contracts;
using Orbe.Modules.Platform.Infrastructure.Persistence;
using Orbe.Web;
using Orbe.Web.Auth;
using Orbe.Web.Http;
using Orbe.Web.Modules;

namespace Orbe.Modules.Platform.Infrastructure;

public sealed class PlatformModule : IModule, IModuleMigrator
{
    public string Code => PlatformModuleInfo.Code;

    public bool IsCore => true;

    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<PlatformDbContext>(
            PlatformModuleInfo.Schema,
            sp => sp.GetRequiredService<IOptions<DatabaseOptions>>().Value.ConnectionString);
        services.Configure<PlatformHostOptions>(configuration.GetSection(PlatformHostOptions.Section));
        services.AddScoped(sp => sp.GetRequiredService<IOptions<PlatformHostOptions>>().Value);
        services.AddScoped<ITenantRepository, TenantRepository>();
        services.AddScoped<TenantServices>();

        // Substitui as implementações provisórias registradas pelo Orbe.Web (TryAdd).
        services.AddScoped<IModuleAccess>(sp => sp.GetRequiredService<TenantServices>());
        services.AddScoped<ITenantHostResolver>(sp => sp.GetRequiredService<TenantServices>());
        services.AddScoped<ITenantDirectory>(sp => sp.GetRequiredService<TenantServices>());
        services.AddScoped<ITenantAccessGuard>(sp => sp.GetRequiredService<TenantServices>());
        services.AddScoped<ITenantCache>(sp => sp.GetRequiredService<TenantServices>());
        services.AddSingleton<IDnsVerifier, DnsTxtVerifier>();
        services.AddScoped<IActiveTenantDirectory, ActiveTenantDirectory>();
        services.AddHandlersFromAssembly(typeof(ITenantRepository).Assembly);

        if (configuration.GetValue("Outbox:Enabled", true))
        {
            services.AddSingleton<IHostedService, OutboxProcessor<PlatformDbContext>>();
        }
    }

    public void MapEndpoints(IEndpointRouteBuilder api)
    {
        // ---------- Público: catálogo e cadastro ----------
        var pub = api.MapGroup("/public/platform").WithTags("Public").AllowAnonymous().RequireRateLimiting(WebComposition.PublicRateLimit);

        pub.MapGet("/catalog", async (IDispatcher d, CancellationToken ct) => (await d.Send(new GetCatalogQuery(), ct)).ToHttp())
            .Produces<CatalogDto>()
            .WithName("GetPlatformCatalog");

        pub.MapGet("/segments", async (string? q, IDispatcher d, CancellationToken ct) => (await d.Send(new SearchSegmentsQuery(q), ct)).ToHttp())
            .Produces<IReadOnlyList<SegmentDto>>()
            .WithName("SearchSegments");

        pub.MapPost("/signup", async (SignupCommand body, IDispatcher d, CancellationToken ct) =>
                (await d.Send(body, ct)).ToCreated(r => $"/api/v1/platform/tenant"))
            .Produces<SignupResult>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithName("Signup");

        // ---------- Conta atual ----------
        var platform = api.MapGroup("/platform").WithTags("Platform");

        platform.MapGet("/tenant", async (IDispatcher d, CancellationToken ct) => (await d.Send(new GetCurrentTenantQuery(), ct)).ToHttp())
            .RequireAuthorization()
            .Produces<TenantSummaryDto>()
            .WithName("GetCurrentTenant");

        platform.MapPost("/modules/{code}/enable", async (string code, IDispatcher d, CancellationToken ct) => (await d.Send(new SetModuleCommand(code, true), ct)).ToHttp())
            .RequirePermission(PlatformPermissions.ModulesWrite)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithName("EnableModule");

        platform.MapPost("/modules/{code}/disable", async (string code, IDispatcher d, CancellationToken ct) => (await d.Send(new SetModuleCommand(code, false), ct)).ToHttp())
            .RequirePermission(PlatformPermissions.ModulesWrite)
            .Produces(StatusCodes.Status204NoContent)
            .WithName("DisableModule");

        platform.MapPost("/domains", async (AddDomainRequest body, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new AddDomainCommand(body.Host), ct)).ToCreated(r => $"/api/v1/platform/tenant"))
            .RequirePermission(PlatformPermissions.DomainsWrite)
            .Produces<DomainDto>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .WithName("AddDomain");

        platform.MapPost("/domains/{id:guid}/verify", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new VerifyDomainCommand(id), ct)).ToHttp())
            .RequirePermission(PlatformPermissions.DomainsWrite)
            .Produces<DomainDto>()
            .ProducesValidationProblem()
            .WithName("VerifyDomain");

        // ---------- Console (equipe da plataforma) ----------
        var console = api.MapGroup("/console").WithTags("Console").RequirePlatformAdmin();

        console.MapGet("/tenants", async (string? q, string? status, int? page, int? pageSize, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new SearchTenantsQuery(q, status, page ?? 1, pageSize ?? 25), ct)).ToHttp())
            .Produces<PagedResult<ConsoleTenantDto>>()
            .WithName("ConsoleSearchTenants");

        console.MapPost("/tenants/{id:guid}/status/{action}", async (Guid id, string action, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new SetTenantStatusCommand(id, action), ct)).ToHttp())
            .Produces(StatusCodes.Status204NoContent)
            .WithName("ConsoleSetTenantStatus");

        console.MapPost("/dunning/run", async (IDispatcher d, CancellationToken ct) => (await d.Send(new RunDunningCommand(), ct)).ToHttp())
            .Produces<int>()
            .WithName("ConsoleRunDunning");
    }

    public async Task MigrateAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        await services.GetRequiredService<PlatformDbContext>().Database.MigrateAsync(cancellationToken);
}

public sealed record AddDomainRequest(string Host);
