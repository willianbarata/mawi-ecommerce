using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Orbe.Application;
using Orbe.Application.Abstractions;
using Orbe.Application.Messaging;
using Orbe.Infrastructure;
using Orbe.Infrastructure.Outbox;
using Orbe.Infrastructure.Persistence;
using Orbe.Modules.Catalog.Contracts;
using Orbe.Modules.Pos.Application;
using Orbe.Modules.Pos.Contracts;
using Orbe.Modules.Pos.Domain;
using Orbe.Web.Auth;
using Orbe.Web.Http;
using Orbe.Web.Modules;

namespace Orbe.Modules.Pos.Infrastructure;

public sealed class PosDbContext(DbContextOptions<PosDbContext> options, IServiceProvider services) : ModuleDbContext(options, services)
{
    public override string Schema => PosModuleInfo.Schema;

    public DbSet<PosTerminal> Terminals => Set<PosTerminal>();

    public DbSet<CashSession> Sessions => Set<CashSession>();

    public DbSet<PosSale> Sales => Set<PosSale>();

    public DbSet<PrintJob> PrintJobs => Set<PrintJob>();

    public DbSet<PrintAgent> Agents => Set<PrintAgent>();

    /// <summary>Índice global sem RLS (ADR-008): hash da chave do agente → empresa.</summary>
    public DbSet<PrintAgentKey> AgentKeys => Set<PrintAgentKey>();

    protected override void BeforeConfigurations(ModelBuilder modelBuilder)
    {
        modelBuilder.Ignore<TerminalSettings>();
        modelBuilder.Ignore<ScaleLabelSettings>();
        modelBuilder.Ignore<CashMovement>();
        modelBuilder.Ignore<CashCount>();
        modelBuilder.Ignore<PrintLine>();
        modelBuilder.Ignore<MethodTotal>();
    }
}

internal sealed class TerminalConfiguration : IEntityTypeConfiguration<PosTerminal>
{
    public void Configure(EntityTypeBuilder<PosTerminal> b)
    {
        b.ToTable("terminals");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(60);
        b.Property(x => x.PairingCodeHash).HasMaxLength(64);
        b.Property(x => x.DeviceKeyHash).HasMaxLength(64);
        b.Property(x => x.DeviceName).HasMaxLength(60);
        b.Property(x => x.Settings).HasColumnName("settings").HasJsonConversion();
    }
}

internal sealed class SessionConfiguration : IEntityTypeConfiguration<CashSession>
{
    public void Configure(EntityTypeBuilder<CashSession> b)
    {
        b.ToTable("cash_sessions");
        b.HasKey(x => x.Id);
        b.Property(x => x.OperatorName).HasMaxLength(80);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(10);
        b.Property(x => x.OpeningAmount).HasPrecision(18, 2);
        b.Property(x => x.CountedCash).HasPrecision(18, 2);
        b.Property(x => x.ExpectedCash).HasPrecision(18, 2);
        b.Property(x => x.Difference).HasPrecision(18, 2);
        b.Property(x => x.CloseNotes).HasMaxLength(300);
        b.Ignore(x => x.Movements);
        b.Ignore(x => x.Count);
        b.Property<List<CashMovement>>("_movements").HasColumnName("movements").HasJsonConversion();
        b.Property<List<CashCount>>("_count").HasColumnName("count").HasJsonConversion();
        b.HasIndex(x => new { x.TenantId, x.TerminalId, x.Status });

        // Um caixa aberto por terminal (dois aparelhos abrindo ao mesmo tempo não criam duas sessões).
        b.HasIndex(x => new { x.TenantId, x.TerminalId }).IsUnique().HasFilter("status = 'Open'").HasDatabaseName("ux_cash_sessions_open_terminal");
    }
}

internal sealed class PosSaleConfiguration : IEntityTypeConfiguration<PosSale>
{
    public void Configure(EntityTypeBuilder<PosSale> b)
    {
        b.ToTable("sales");
        b.HasKey(x => x.Id);
        b.Property(x => x.Total).HasPrecision(18, 2);
        b.Property(x => x.Change).HasPrecision(18, 2);
        b.HasIndex(x => new { x.TenantId, x.ClientId }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.OrderId });
        b.HasIndex(x => new { x.TenantId, x.SessionId });
    }
}

internal sealed class PrintJobConfiguration : IEntityTypeConfiguration<PrintJob>
{
    public void Configure(EntityTypeBuilder<PrintJob> b)
    {
        b.ToTable("print_jobs");
        b.HasKey(x => x.Id);
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Title).HasMaxLength(80);
        b.Property(x => x.Error).HasMaxLength(300);
        b.Ignore(x => x.Lines);
        b.Property<List<PrintLine>>("_lines").HasColumnName("lines").HasJsonConversion();
        b.HasIndex(x => new { x.TenantId, x.TerminalId, x.Status, x.QueuedAt });
    }
}

internal sealed class PrintAgentConfiguration : IEntityTypeConfiguration<PrintAgent>
{
    public void Configure(EntityTypeBuilder<PrintAgent> b)
    {
        b.ToTable("print_agents");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(60);
        b.Property(x => x.KeyHash).HasMaxLength(64);
        b.Property(x => x.Version).HasMaxLength(30);
    }
}

internal sealed class PrintAgentKeyConfiguration : IEntityTypeConfiguration<PrintAgentKey>
{
    public void Configure(EntityTypeBuilder<PrintAgentKey> b)
    {
        b.ToTable("print_agent_keys");
        b.HasKey(x => x.KeyHash);
        b.Property(x => x.KeyHash).HasMaxLength(64);
    }
}

internal sealed class PosRepository(PosDbContext db) : IPosRepository
{
    public async Task<IReadOnlyList<PosTerminal>> ListTerminalsAsync(CancellationToken cancellationToken) => await db.Terminals.ToListAsync(cancellationToken);

    public Task<PosTerminal?> GetTerminalAsync(Guid id, CancellationToken cancellationToken) => db.Terminals.SingleOrDefaultAsync(t => t.Id == id, cancellationToken);

    public Task<CashSession?> GetOpenSessionAsync(Guid terminalId, CancellationToken cancellationToken) =>
        db.Sessions.SingleOrDefaultAsync(s => s.TerminalId == terminalId && s.Status == CashSessionStatus.Open, cancellationToken);

    public Task<CashSession?> GetSessionAsync(Guid id, CancellationToken cancellationToken) => db.Sessions.SingleOrDefaultAsync(s => s.Id == id, cancellationToken);

    public Task<CashSession?> GetLastClosedSessionAsync(Guid terminalId, CancellationToken cancellationToken) =>
        db.Sessions.Where(s => s.TerminalId == terminalId && s.Status == CashSessionStatus.Closed).OrderByDescending(s => s.ClosedAt).FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<CashSession>> ListSessionsAsync(Guid? terminalId, int take, CancellationToken cancellationToken) =>
        await db.Sessions.Where(s => terminalId == null || s.TerminalId == terminalId).OrderByDescending(s => s.OpenedAt).Take(take).ToListAsync(cancellationToken);

    public Task<PosSale?> GetSaleByClientIdAsync(Guid clientId, CancellationToken cancellationToken) => db.Sales.SingleOrDefaultAsync(s => s.ClientId == clientId, cancellationToken);

    public Task<PosSale?> GetSaleByOrderAsync(Guid orderId, CancellationToken cancellationToken) => db.Sales.SingleOrDefaultAsync(s => s.OrderId == orderId, cancellationToken);

    public async Task<IReadOnlyList<PosSale>> ListSessionSalesAsync(Guid sessionId, CancellationToken cancellationToken) => await db.Sales.Where(s => s.SessionId == sessionId).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<PrintJob>> ListJobsAsync(Guid terminalId, int take, CancellationToken cancellationToken) =>
        await db.PrintJobs.Where(j => j.TerminalId == terminalId).OrderByDescending(j => j.QueuedAt).Take(take).ToListAsync(cancellationToken);

    public Task<PrintJob?> NextJobAsync(Guid terminalId, CancellationToken cancellationToken) =>
        db.PrintJobs.Where(j => j.TerminalId == terminalId && (j.Status == PrintJobStatus.Pending || j.Status == PrintJobStatus.Printing)).OrderBy(j => j.QueuedAt).FirstOrDefaultAsync(cancellationToken);

    public Task<PrintJob?> GetJobAsync(Guid id, CancellationToken cancellationToken) => db.PrintJobs.SingleOrDefaultAsync(j => j.Id == id, cancellationToken);

    public Task<PrintAgent?> GetAgentAsync(Guid id, CancellationToken cancellationToken) => db.Agents.SingleOrDefaultAsync(a => a.Id == id, cancellationToken);

    public async Task<IReadOnlyList<PrintAgent>> ListAgentsAsync(Guid terminalId, CancellationToken cancellationToken) => await db.Agents.Where(a => a.TerminalId == terminalId).ToListAsync(cancellationToken);

    public void Add<T>(T entity)
        where T : class => db.Add(entity);

    public void Remove<T>(T entity)
        where T : class => db.Remove(entity);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}

internal sealed class PrintAgentKeyIndex(PosDbContext db) : IPrintAgentKeyIndex
{
    public Task<PrintAgentKey?> FindAsync(string keyHash, CancellationToken cancellationToken) =>
        db.AgentKeys.AsNoTracking().SingleOrDefaultAsync(k => k.KeyHash == keyHash, cancellationToken);
}

internal sealed class HttpPosDevice(IHttpContextAccessor http) : IPosDevice
{
    public string? DeviceKey => http.HttpContext?.Request.Headers[PosHeaders.DeviceKey].ToString() is { Length: > 0 } key ? key : null;
}

internal sealed class MemoryPosCatalogCache(IMemoryCache cache) : IPosCatalogCache
{
    public async Task<IReadOnlyList<PosCatalogItem>> GetAsync(Guid tenantId, Func<Task<IReadOnlyList<PosCatalogItem>>> factory, CancellationToken cancellationToken)
    {
        var key = $"pos:catalog:{tenantId}";
        if (cache.TryGetValue(key, out IReadOnlyList<PosCatalogItem>? items) && items is not null)
        {
            return items;
        }

        items = await factory();
        cache.Set(key, items, TimeSpan.FromSeconds(30));
        return items;
    }
}

internal sealed class PosDesignFactory : IDesignTimeDbContextFactory<PosDbContext>
{
    public PosDbContext CreateDbContext(string[] args)
    {
        var services = new ServiceCollection().AddOrbeInfrastructure().BuildServiceProvider();
        var options = new DbContextOptionsBuilder<PosDbContext>()
            .UseNpgsql("Host=localhost;Database=orbe", o => o.MigrationsHistoryTable("__ef_migrations_history", PosModuleInfo.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;
        return new PosDbContext(options, services);
    }
}

public sealed class PosModule : IModule, IModuleMigrator
{
    public string Code => PosModuleInfo.Code;

    public bool IsCore => true;

    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<PosDbContext>(PosModuleInfo.Schema, sp => sp.GetRequiredService<IOptions<DatabaseOptions>>().Value.ConnectionString);
        services.AddHttpContextAccessor();
        services.AddMemoryCache();
        services.AddScoped<IPosRepository, PosRepository>();
        services.AddScoped<IPrintAgentKeyIndex, PrintAgentKeyIndex>();
        services.AddScoped<IPosDevice, HttpPosDevice>();
        services.AddSingleton<IPosCatalogCache, MemoryPosCatalogCache>();
        services.AddScoped<DeviceGuard>();
        services.AddScoped<PosSaleProcessor>();
        services.AddScoped<IPosPrintQueue, PosPrintQueue>();
        services.AddHandlersFromAssembly(typeof(IPosRepository).Assembly);
        if (configuration.GetValue("Outbox:Enabled", true))
        {
            services.AddSingleton<IHostedService, OutboxProcessor<PosDbContext>>();
        }
    }

    public async Task MigrateAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        await services.GetRequiredService<PosDbContext>().Database.MigrateAsync(cancellationToken);

    public void MapEndpoints(IEndpointRouteBuilder api)
    {
        var g = api.MapGroup("/pos").WithTags("Pos");

        // Terminais (painel)
        g.MapGet("/terminals", async (IDispatcher d, CancellationToken ct) => (await d.Send(new ListTerminalsQuery(), ct)).ToHttp())
            .RequirePermission(PosPermissions.SalesWrite).Produces<IReadOnlyList<TerminalDto>>().WithName("ListPosTerminals");
        g.MapPost("/terminals", async (SaveTerminalCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body with { Id = null }, ct)).ToHttp())
            .RequirePermission(PosPermissions.TerminalsManage).Produces<TerminalDto>().ProducesValidationProblem().WithName("CreatePosTerminal");
        g.MapPut("/terminals/{id:guid}", async (Guid id, SaveTerminalCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body with { Id = id }, ct)).ToHttp())
            .RequirePermission(PosPermissions.TerminalsManage).Produces<TerminalDto>().ProducesValidationProblem().WithName("UpdatePosTerminal");
        g.MapPost("/terminals/{id:guid}/pairing-code", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new NewPairingCodeCommand(id), ct)).ToHttp())
            .RequirePermission(PosPermissions.TerminalsManage).Produces<PairingCodeDto>().WithName("NewPosPairingCode");
        g.MapPost("/terminals/pair", async (PairDeviceCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body, ct)).ToHttp())
            .RequirePermission(PosPermissions.SalesWrite).Produces<PairedDeviceDto>().ProducesValidationProblem().WithName("PairPosDevice");
        g.MapGet("/terminals/{id:guid}/device", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new GetDeviceTerminalQuery(id), ct)).ToHttp())
            .RequirePermission(PosPermissions.SalesWrite).Produces<TerminalDto>().WithName("GetPosDeviceTerminal");
        g.MapGet("/terminals/{id:guid}/print-jobs", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new ListPrintJobsQuery(id), ct)).ToHttp())
            .RequirePermission(PosPermissions.SalesWrite).Produces<IReadOnlyList<PrintJobDto>>().WithName("ListPosPrintJobs");
        g.MapPost("/terminals/{id:guid}/print-test", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new TestPrintCommand(id), ct)).ToHttp())
            .RequirePermission(PosPermissions.SalesWrite).Produces<PrintJobDto>().WithName("PosPrintTest");
        g.MapGet("/terminals/{id:guid}/agents", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new ListPrintAgentsQuery(id), ct)).ToHttp())
            .RequirePermission(PosPermissions.TerminalsManage).Produces<IReadOnlyList<PrintAgentDto>>().WithName("ListPosPrintAgents");
        g.MapPost("/terminals/{id:guid}/agents", async (Guid id, CreateAgentRequest body, IDispatcher d, CancellationToken ct) => (await d.Send(new CreatePrintAgentCommand(id, body.Name), ct)).ToHttp())
            .RequirePermission(PosPermissions.TerminalsManage).Produces<PrintAgentCreatedDto>().WithName("CreatePosPrintAgent");

        // Caixa (aparelho pareado: cabeçalho X-Pos-Device)
        g.MapGet("/terminals/{id:guid}/session", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new GetCurrentSessionQuery(id), ct)).ToHttp())
            .RequirePermission(PosPermissions.CashManage).Produces<CashSessionDto>().WithName("GetPosSession");
        g.MapGet("/terminals/{id:guid}/session/suggested-opening", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new SuggestedOpeningQuery(id), ct)).ToHttp())
            .RequirePermission(PosPermissions.CashManage).Produces<decimal>().WithName("GetPosSuggestedOpening");
        g.MapPost("/terminals/{id:guid}/session/open", async (Guid id, OpenSessionRequest body, IDispatcher d, CancellationToken ct) => (await d.Send(new OpenSessionCommand(id, body.OpeningAmount, body.OperatorName), ct)).ToHttp())
            .RequirePermission(PosPermissions.CashManage).Produces<CashSessionDto>().ProducesValidationProblem().WithName("OpenPosSession");
        g.MapPost("/terminals/{id:guid}/session/movements", async (Guid id, CashMovementRequest body, IDispatcher d, CancellationToken ct) => (await d.Send(new CashMovementCommand(id, body.Kind, body.Amount, body.Reason, body.SupervisorToken), ct)).ToHttp())
            .RequirePermission(PosPermissions.CashManage).Produces<CashSessionDto>().ProducesValidationProblem().WithName("AddPosCashMovement");
        g.MapPost("/terminals/{id:guid}/session/close", async (Guid id, CloseSessionRequest body, IDispatcher d, CancellationToken ct) => (await d.Send(new CloseSessionCommand(id, body.Count, body.Blind, body.Notes), ct)).ToHttp())
            .RequirePermission(PosPermissions.CashManage).Produces<CashSessionDto>().ProducesValidationProblem().WithName("ClosePosSession");
        g.MapGet("/sessions", async (Guid? terminalId, IDispatcher d, CancellationToken ct) => (await d.Send(new ListSessionsQuery(terminalId), ct)).ToHttp())
            .RequirePermission(PosPermissions.ReportsRead).Produces<IReadOnlyList<CashSessionDto>>().WithName("ListPosSessions");
        g.MapGet("/sessions/{id:guid}/report", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new GetSessionReportQuery(id), ct)).ToHttp())
            .RequirePermission(PosPermissions.ReportsRead).Produces<CashSessionDto>().WithName("GetPosSessionReport");

        // Venda
        g.MapGet("/sync/catalog", async (IDispatcher d, CancellationToken ct) => (await d.Send(new PosCatalogQuery(), ct)).ToHttp())
            .RequirePermission(PosPermissions.SalesWrite).Produces<IReadOnlyList<PosCatalogItem>>().WithName("SyncPosCatalog");
        g.MapGet("/terminals/{id:guid}/lookup", async (Guid id, string code, IDispatcher d, CancellationToken ct) => (await d.Send(new PosLookupQuery(id, code), ct)).ToHttp())
            .RequirePermission(PosPermissions.SalesWrite).Produces<PosLookupDto>().ProducesProblem(StatusCodes.Status404NotFound).WithName("PosLookup");
        g.MapPost("/sales/preview", async (PosPreviewCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body, ct)).ToHttp())
            .RequirePermission(PosPermissions.SalesWrite).Produces<PosPreviewDto>().WithName("PreviewPosSale");
        g.MapPost("/sales", async (PosSaleCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body, ct)).ToHttp())
            .RequirePermission(PosPermissions.SalesWrite).Produces<PosSaleResultDto>().ProducesValidationProblem().WithName("CreatePosSale");
        g.MapPost("/sales/batch", async (PosSaleBatchCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body, ct)).ToHttp())
            .RequirePermission(PosPermissions.SalesWrite).Produces<IReadOnlyList<PosBatchItemResultDto>>().WithName("CreatePosSalesBatch");
        g.MapGet("/terminals/{id:guid}/sales", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new ListSessionSalesQuery(id), ct)).ToHttp())
            .RequirePermission(PosPermissions.SalesWrite).Produces<IReadOnlyList<PosSaleListItemDto>>().WithName("ListPosSessionSales");
        g.MapPost("/terminals/{id:guid}/sales/{orderId:guid}/cancel", async (Guid id, Guid orderId, CancelSaleRequest body, IDispatcher d, CancellationToken ct) => (await d.Send(new CancelPosSaleCommand(id, orderId, body.Reason), ct)).ToHttp())
            .RequirePermission(PosPermissions.SalesCancel).Produces(StatusCodes.Status204NoContent).ProducesValidationProblem().WithName("CancelPosSale");

        // Agente de impressão: sem login; a empresa vem da chave (índice global, ADR-008).
        var agent = api.MapGroup("/agent").WithTags("Pos - Print agent").AllowAnonymous();
        agent.MapGet("/jobs/next", async (HttpContext http, IDispatcher d, CancellationToken ct) =>
        {
            var found = await ResolveAgentAsync(http, ct);
            return found is null ? Results.Unauthorized() : (await d.Send(new AgentNextJobQuery(found.AgentId, http.Request.Headers["X-Agent-Version"].ToString()), ct)).ToHttp();
        }).Produces<PrintJobDto>().WithName("AgentNextPrintJob");
        agent.MapPost("/jobs/{id:guid}/result", async (Guid id, AgentResultRequest body, HttpContext http, IDispatcher d, CancellationToken ct) =>
        {
            var found = await ResolveAgentAsync(http, ct);
            return found is null ? Results.Unauthorized() : (await d.Send(new AgentJobResultCommand(found.AgentId, id, body.Ok, body.Error), ct)).ToHttp();
        }).Produces(StatusCodes.Status204NoContent).WithName("AgentPrintJobResult");
    }

    private static async Task<PrintAgentKey?> ResolveAgentAsync(HttpContext http, CancellationToken ct)
    {
        var key = http.Request.Headers[PosHeaders.AgentKey].ToString();
        if (string.IsNullOrWhiteSpace(key) || key.Length > 100)
        {
            return null;
        }

        var services = http.RequestServices;
        var found = await services.GetRequiredService<IPrintAgentKeyIndex>().FindAsync(PosTerminal.Hash(key.Trim()), ct);
        if (found is not null)
        {
            services.GetRequiredService<ITenantContextSetter>().SetTenant(found.TenantId);
        }

        return found;
    }
}

public sealed record CreateAgentRequest(string Name);

public sealed record OpenSessionRequest(decimal OpeningAmount, string? OperatorName);

public sealed record CashMovementRequest(string Kind, decimal Amount, string Reason, string? SupervisorToken);

public sealed record CloseSessionRequest(IReadOnlyList<CashCountDto> Count, bool Blind, string? Notes);

public sealed record CancelSaleRequest(string Reason);

public sealed record AgentResultRequest(bool Ok, string? Error);
