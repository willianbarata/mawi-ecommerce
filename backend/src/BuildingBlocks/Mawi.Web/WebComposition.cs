using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using Mawi.Application;
using Mawi.Application.Abstractions;
using Mawi.Infrastructure;
using Mawi.Infrastructure.Idempotency;
using Mawi.Infrastructure.Persistence;
using Mawi.Infrastructure.Security;
using Mawi.Infrastructure.Storage;
using Mawi.Web.Auth;
using Mawi.Web.Http;
using Mawi.Web.Idempotency;
using Mawi.Web.Modules;
using Mawi.Web.Realtime;
using Mawi.Web.Tenancy;

namespace Mawi.Web;

/// <summary>Composição padrão da API: um único ponto que todo host (API, testes) usa.</summary>
public static class WebComposition
{
    public const string ApiPrefix = "/api/v1";
    public const string PublicRateLimit = "public";

    public static IServiceCollection AddMawiWeb(this IServiceCollection services, IConfiguration configuration, IReadOnlyList<IModule> modules)
    {
        services.AddMawiApplication();
        services.AddMawiInfrastructure();

        services.Configure<DatabaseOptions>(configuration.GetSection(DatabaseOptions.Section));

        // Dados sensíveis em coluna (AES-GCM, chave por ambiente). Em produção a chave de desenvolvimento é recusada.
        services.AddSingleton<ISensitiveDataProtector>(sp => AesGcmSensitiveDataProtector.FromConfiguration(
            configuration[AesGcmSensitiveDataProtector.ConfigurationKey],
            sp.GetRequiredService<Microsoft.Extensions.Hosting.IHostEnvironment>().EnvironmentName == "Production"));

        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUser, CurrentUser>();
        services.TryAddScoped<IModuleAccess, AllModulesEnabled>();
        services.TryAddScoped<ITenantHostResolver, NoTenantHostResolver>();
        services.TryAddScoped<ITenantDirectory, EmptyTenantDirectory>();

        services.AddProblemDetails();
        services.AddExceptionHandler<GlobalExceptionHandler>();

        // Autenticação JWT (tokens emitidos pelo módulo Identity — F1).
        // Opções lidas na resolução (não no registro), para respeitar overrides de configuração (testes, cofre).
        services.Configure<JwtOptions>(configuration.GetSection(JwtOptions.Section));
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<Microsoft.Extensions.Options.IOptions<JwtOptions>>((options, jwtOptions) =>
            {
                var jwt = jwtOptions.Value;
                if (Encoding.UTF8.GetByteCount(jwt.SigningKey) < 32)
                {
                    throw new InvalidOperationException("Jwt:SigningKey deve ter pelo menos 32 bytes.");
                }

                options.MapInboundClaims = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidIssuer = jwt.Issuer,
                    ValidAudience = jwt.Audience,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.SigningKey)),
                    ValidateIssuerSigningKey = true,
                    ClockSkew = TimeSpan.FromSeconds(30),
                    NameClaimType = MawiClaims.UserId,
                };

                // SignalR envia o token pela query string.
                options.Events = new JwtBearerEvents
                {
                    OnMessageReceived = ctx =>
                    {
                        var token = ctx.Request.Query["access_token"];
                        if (!string.IsNullOrEmpty(token) && ctx.HttpContext.Request.Path.StartsWithSegments("/hubs"))
                        {
                            ctx.Token = token;
                        }

                        return Task.CompletedTask;
                    },
                };
            });
        services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();
        services.AddSingleton<IAuthorizationHandler, PermissionHandler>();
        services.AddAuthorization(options =>
            options.AddPolicy(PlatformAdmin.Policy, p => p
                .RequireAuthenticatedUser()
                .RequireClaim(MawiClaims.Scope, PlatformAdmin.Scope)
                .RequireClaim(MawiClaims.AuthenticationMethod, MawiClaims.MfaAuthenticationMethod)));
        services.AddMemoryCache();

        // Idempotência.
        services.AddDbContext<IdempotencyDbContext>((sp, o) => o
            .UseNpgsql(
                sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<DatabaseOptions>>().Value.ConnectionString,
                npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history", IdempotencyDbContext.Schema))
            .UseSnakeCaseNamingConvention());
        services.AddScoped<IIdempotencyStore, IdempotencyStore>();

        // Storage.
        services.Configure<StorageOptions>(configuration.GetSection(StorageOptions.Section));
        services.AddSingleton<IFileStorage>(sp => new S3FileStorage(sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<StorageOptions>>().Value));

        // Tempo real.
        services.AddSignalR();
        services.AddSingleton<IRealtimeNotifier, SignalRNotifier>();

        // Limite de requisições: público por IP, autenticado por tenant.
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy(PublicRateLimit, ctx => RateLimitPartition.GetFixedWindowLimiter(
                ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 120, Window = TimeSpan.FromMinutes(1) }));
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(ctx =>
                RateLimitPartition.GetFixedWindowLimiter(
                    ctx.User.FindFirst(MawiClaims.TenantId)?.Value ?? ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions { PermitLimit = 1200, Window = TimeSpan.FromMinutes(1) }));
        });

        services.AddOpenApi(options =>
            options.AddSchemaTransformer((schema, context, _) =>
            {
                // Arquivos (PDF, imagens): "string/binary" — o cliente gerado recebe Blob.
                if (typeof(Stream).IsAssignableFrom(context.JsonTypeInfo.Type))
                {
                    schema.Type = "string";
                    schema.Format = "binary";
                    schema.Properties.Clear();
                    schema.Required.Clear();
                }

                return Task.CompletedTask;
            }));
        services.AddHealthChecks()
            .AddNpgSql(sp => sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<DatabaseOptions>>().Value.ConnectionString, name: "postgres", tags: ["ready"]);

        // OpenTelemetry (OTLP): pendente até o upgrade para .NET 10 — ver docs/RELATORIO-NOITE.md.

        foreach (var module in modules)
        {
            module.Register(services, configuration);
        }

        return services;
    }

    public static WebApplication UseMawiWeb(this WebApplication app, IReadOnlyList<IModule> modules)
    {
        app.UseExceptionHandler();
        app.UseStatusCodePages();
        app.UseAuthentication();
        app.UseMiddleware<TenantResolutionMiddleware>();
        app.UseMiddleware<TenantAccessGuardMiddleware>();
        app.UseRateLimiter();
        app.UseAuthorization();
        app.UseMiddleware<IdempotencyMiddleware>();

        app.MapHealthChecks("/health/live", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions { Predicate = _ => false });
        app.MapHealthChecks("/health/ready", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions { Predicate = c => c.Tags.Contains("ready") });
        app.MapOpenApi();
        app.MapHub<MawiHub>("/hubs/realtime");

        var api = app.MapGroup(ApiPrefix);
        foreach (var module in modules)
        {
            module.MapEndpoints(api);
        }

        return app;
    }
}
