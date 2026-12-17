using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Mawi.Application;
using Mawi.Application.Abstractions;
using Mawi.Application.Messaging;
using Mawi.Application.Pagination;
using Mawi.Infrastructure;
using Mawi.Infrastructure.Persistence;
using Mawi.Modules.Audit.Application;
using Mawi.Modules.Audit.Contracts;
using Mawi.Modules.Audit.Domain;
using Mawi.SharedKernel.Time;
using Mawi.Web.Auth;
using Mawi.Web.Http;
using Mawi.Web.Modules;

namespace Mawi.Modules.Audit.Infrastructure;

public sealed class AuditDbContext(DbContextOptions<AuditDbContext> options, IServiceProvider services) : ModuleDbContext(options, services)
{
    public override string Schema => AuditModuleInfo.Schema;

    public DbSet<AuditEntry> Entries => Set<AuditEntry>();

    protected override void BeforeConfigurations(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<AuditEntry>(b =>
        {
            b.ToTable("entries");
            b.HasKey(x => x.Id);
            b.Property(x => x.Action).HasMaxLength(60);
            b.Property(x => x.EntityType).HasMaxLength(60);
            b.Property(x => x.EntityId).HasMaxLength(60);
            b.Property(x => x.Summary).HasMaxLength(500);
            b.Property(x => x.Data).HasColumnType("jsonb");
            b.Property(x => x.IpAddress).HasMaxLength(45);
            b.HasIndex(x => new { x.TenantId, x.OccurredAt });
            b.HasIndex(x => new { x.TenantId, x.EntityType, x.EntityId });
        });
    }
}

/// <summary>
/// Grava cada evento em transação própria (não se perde se a operação principal falhar depois)
/// e nunca derruba a requisição por erro de auditoria (registra em log).
/// </summary>
internal sealed class AuditLog(
    AuditDbContext db,
    ITenantContext tenant,
    ICurrentUser user,
    IClock clock,
    IHttpContextAccessor http,
    ILogger<AuditLog> logger) : IAuditLog
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task RecordAsync(string action, string entityType, string? entityId, string summary, object? data = null, CancellationToken cancellationToken = default)
    {
        if (tenant.TenantId is not { } tenantId)
        {
            return;
        }

        try
        {
            db.Entries.Add(new AuditEntry(
                tenantId,
                clock.UtcNow,
                user.UserId,
                action,
                entityType,
                entityId,
                summary,
                data is null ? null : JsonSerializer.Serialize(data, Json),
                http.HttpContext?.Connection.RemoteIpAddress?.ToString()));
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is DbUpdateException or InvalidOperationException)
        {
            logger.LogError(ex, "Falha ao gravar auditoria {Action}", action);
        }
    }
}

internal sealed class AuditQueries(AuditDbContext db) : IAuditQueries
{
    public async Task<PagedResult<AuditEntryDto>> SearchAsync(string? action, string? entityType, string? entityId, DateTimeOffset? from, DateTimeOffset? to, PageRequest page, CancellationToken cancellationToken)
    {
        var query = db.Entries.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(action))
        {
            query = query.Where(e => e.Action == action);
        }

        if (!string.IsNullOrWhiteSpace(entityType))
        {
            query = query.Where(e => e.EntityType == entityType);
        }

        if (!string.IsNullOrWhiteSpace(entityId))
        {
            query = query.Where(e => e.EntityId == entityId);
        }

        if (from is not null)
        {
            query = query.Where(e => e.OccurredAt >= from);
        }

        if (to is not null)
        {
            query = query.Where(e => e.OccurredAt < to);
        }

        var total = await query.LongCountAsync(cancellationToken);
        var items = await query.OrderByDescending(e => e.OccurredAt).Skip(page.Skip).Take(page.SafePageSize)
            .Select(e => new AuditEntryDto(e.Id, e.OccurredAt, e.UserId, e.Action, e.EntityType, e.EntityId, e.Summary, e.Data, e.IpAddress))
            .ToListAsync(cancellationToken);
        return new PagedResult<AuditEntryDto>(items, page.SafePage, page.SafePageSize, total);
    }
}

internal sealed class AuditDbContextDesignFactory : IDesignTimeDbContextFactory<AuditDbContext>
{
    public AuditDbContext CreateDbContext(string[] args)
    {
        var services = new ServiceCollection().AddMawiInfrastructure().BuildServiceProvider();
        var options = new DbContextOptionsBuilder<AuditDbContext>()
            .UseNpgsql("Host=localhost;Database=mawi", o => o.MigrationsHistoryTable("__ef_migrations_history", AuditModuleInfo.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;
        return new AuditDbContext(options, services);
    }
}

public sealed class AuditModule : IModule, IModuleMigrator
{
    public string Code => AuditModuleInfo.Code;

    public bool IsCore => true;

    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<AuditDbContext>(AuditModuleInfo.Schema, sp => sp.GetRequiredService<IOptions<DatabaseOptions>>().Value.ConnectionString);
        services.AddScoped<IAuditLog, AuditLog>();
        services.AddScoped<IAuditQueries, AuditQueries>();
        services.AddHandlersFromAssembly(typeof(IAuditQueries).Assembly);
    }

    public void MapEndpoints(IEndpointRouteBuilder api)
    {
        api.MapGet("/audit/entries", async (string? action, string? entityType, string? entityId, DateTimeOffset? from, DateTimeOffset? to, int? page, int? pageSize, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new SearchAuditQuery(action, entityType, entityId, from, to, page ?? 1, pageSize ?? 50), ct)).ToHttp())
            .WithTags("Audit")
            .RequirePermission(AuditPermissions.EntriesRead)
            .Produces<PagedResult<AuditEntryDto>>()
            .WithName("SearchAudit");
    }

    public async Task MigrateAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        await services.GetRequiredService<AuditDbContext>().Database.MigrateAsync(cancellationToken);
}
