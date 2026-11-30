using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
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
using Orbe.Modules.ServiceOrders.Application;
using Orbe.Modules.ServiceOrders.Contracts;
using Orbe.Modules.ServiceOrders.Domain;
using Orbe.Web.Auth;
using Orbe.Web.Http;
using Orbe.Web.Modules;

namespace Orbe.Modules.ServiceOrders.Infrastructure;

public sealed class ServiceOrdersDbContext(DbContextOptions<ServiceOrdersDbContext> options, IServiceProvider services) : ModuleDbContext(options, services)
{
    public override string Schema => ServiceOrdersModuleInfo.Schema;

    public DbSet<ServiceOrderType> Types => Set<ServiceOrderType>();

    public DbSet<ServiceOrderCounter> Counters => Set<ServiceOrderCounter>();

    public DbSet<ServiceOrder> Orders => Set<ServiceOrder>();

    public DbSet<ServiceOrdersSettings> Settings => Set<ServiceOrdersSettings>();

    public DbSet<ChecklistTemplate> ChecklistTemplates => Set<ChecklistTemplate>();

    public DbSet<MaintenanceContract> Contracts => Set<MaintenanceContract>();

    protected override void BeforeConfigurations(ModelBuilder modelBuilder)
    {
        modelBuilder.Ignore<ServiceOrderStatusChange>();
        modelBuilder.Ignore<ServiceOrderTimeEntry>();
        modelBuilder.Ignore<ServiceOrderChecklist>();
        modelBuilder.Ignore<ServiceOrderOrigin>();
        modelBuilder.Ignore<ChecklistField>();
    }
}

internal sealed class ServiceOrderTypeConfiguration : IEntityTypeConfiguration<ServiceOrderType>
{
    public void Configure(EntityTypeBuilder<ServiceOrderType> b)
    {
        b.ToTable("service_order_types");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(80);
    }
}

internal sealed class ServiceOrderCounterConfiguration : IEntityTypeConfiguration<ServiceOrderCounter>
{
    public void Configure(EntityTypeBuilder<ServiceOrderCounter> b)
    {
        b.ToTable("service_order_counters");
        b.HasKey(x => x.Id);
        b.HasIndex(x => x.TenantId).IsUnique();
    }
}

internal sealed class ServiceOrderConfiguration : IEntityTypeConfiguration<ServiceOrder>
{
    public void Configure(EntityTypeBuilder<ServiceOrder> b)
    {
        b.ToTable("service_orders");
        b.HasKey(x => x.Id);
        b.Property(x => x.TypeName).HasMaxLength(80);
        b.Property(x => x.CustomerName).HasMaxLength(160);
        b.Property(x => x.CustomerPhone).HasMaxLength(20);
        b.Property(x => x.AssetLabel).HasMaxLength(200);
        b.Property(x => x.Report).HasMaxLength(2000);
        b.Property(x => x.Diagnosis).HasMaxLength(4000);
        b.Property(x => x.Priority).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.QuoteToken).HasMaxLength(32);
        b.Property(x => x.TrackingToken).HasMaxLength(32);
        b.Property(x => x.ApprovedBy).HasMaxLength(160);
        b.Property(x => x.CancelReason).HasMaxLength(300);
        b.Ignore(x => x.Total);
        b.Ignore(x => x.IsFinal);
        b.Ignore(x => x.History);
        b.Ignore(x => x.IsWarranty);
        b.Ignore(x => x.TimeEntries);
        b.Ignore(x => x.Checklists);
        b.Property(x => x.ResumeStatus).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Source).HasMaxLength(20);
        b.Property(x => x.StorageFee).HasPrecision(18, 2);
        b.Property<List<ServiceOrderStatusChange>>("_history").HasColumnName("history").HasJsonConversion();
        b.Property<List<ServiceOrderTimeEntry>>("_timeEntries").HasColumnName("time_entries").HasJsonConversion();
        b.Property<List<ServiceOrderChecklist>>("_checklists").HasColumnName("checklists").HasJsonConversion();

        b.HasMany(x => x.Items).WithOne().HasForeignKey("ServiceOrderId").IsRequired().OnDelete(DeleteBehavior.Cascade);
        b.Navigation(x => x.Items).HasField("_items").AutoInclude();

        b.HasIndex(x => new { x.TenantId, x.Number }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.QuoteToken }).IsUnique().HasFilter("quote_token IS NOT NULL");
        b.HasIndex(x => new { x.TenantId, x.TrackingToken }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.Status });
        b.HasIndex(x => new { x.TenantId, x.AssetId }).HasFilter("asset_id IS NOT NULL");
        b.HasIndex(x => new { x.TenantId, x.CustomerId });
        b.HasIndex(x => new { x.TenantId, x.CustomerPhone, x.OpenedAt }).HasFilter("source = 'public'");
    }
}

internal sealed class ServiceOrdersSettingsConfiguration : IEntityTypeConfiguration<ServiceOrdersSettings>
{
    public void Configure(EntityTypeBuilder<ServiceOrdersSettings> b)
    {
        b.ToTable("settings");
        b.HasKey(x => x.Id);
        b.Property(x => x.StorageFeePerDay).HasPrecision(18, 2);
        b.HasIndex(x => x.TenantId).IsUnique();
    }
}

internal sealed class ChecklistTemplateConfiguration : IEntityTypeConfiguration<ChecklistTemplate>
{
    public void Configure(EntityTypeBuilder<ChecklistTemplate> b)
    {
        b.ToTable("checklist_templates");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(80);
        b.Property(x => x.Stage).HasConversion<string>().HasMaxLength(10);
        b.Ignore(x => x.Fields);
        b.Ignore(x => x.TypeIds);
        b.Property<List<ChecklistField>>("_fields").HasColumnName("fields").HasJsonConversion();
        b.Property<List<Guid>>("_typeIds").HasColumnName("type_ids").HasJsonConversion();
    }
}

internal sealed class MaintenanceContractConfiguration : IEntityTypeConfiguration<MaintenanceContract>
{
    public void Configure(EntityTypeBuilder<MaintenanceContract> b)
    {
        b.ToTable("maintenance_contracts");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(120);
        b.Property(x => x.CustomerName).HasMaxLength(160);
        b.Property(x => x.CustomerPhone).HasMaxLength(20);
        b.Property(x => x.AssetLabel).HasMaxLength(200);
        b.Property(x => x.Services).HasMaxLength(2000);
        b.Property(x => x.Value).HasPrecision(18, 2);
        b.Ignore(x => x.NextDueDate);
        b.HasIndex(x => new { x.TenantId, x.CustomerId });
    }
}

internal sealed class ServiceOrderItemConfiguration : IEntityTypeConfiguration<ServiceOrderItem>
{
    public void Configure(EntityTypeBuilder<ServiceOrderItem> b)
    {
        b.ToTable("service_order_items");
        b.HasKey(x => x.Id);
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(10);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(10);
        b.Property(x => x.Description).HasMaxLength(200);
        b.Property(x => x.OptionGroup).HasMaxLength(60);
        b.Property(x => x.Quantity).HasPrecision(18, 3);
        b.Property(x => x.UnitPrice).HasPrecision(18, 2);
        b.Ignore(x => x.Total);
    }
}

internal sealed class ServiceOrderRepository(ServiceOrdersDbContext db, ITenantContext tenant) : IServiceOrderRepository
{
    public async Task<IReadOnlyList<ServiceOrderType>> ListTypesAsync(CancellationToken cancellationToken) => await db.Types.ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<ServiceOrder>> SearchAsync(ServiceOrderStatus? status, Guid? technicianUserId, Guid? customerId, Guid? assetId, string? text, int take, CancellationToken cancellationToken)
    {
        var q = db.Orders.AsQueryable();
        if (status is { } s)
        {
            q = q.Where(x => x.Status == s);
        }

        if (technicianUserId is { } tech)
        {
            q = q.Where(x => x.TechnicianUserId == tech);
        }

        if (customerId is { } customer)
        {
            q = q.Where(x => x.CustomerId == customer);
        }

        if (assetId is { } asset)
        {
            q = q.Where(x => x.AssetId == asset);
        }

        if (!string.IsNullOrWhiteSpace(text))
        {
            var term = text.Trim();
            if (long.TryParse(term, out var number))
            {
                q = q.Where(x => x.Number == number || x.CustomerPhone!.Contains(term));
            }
            else
            {
                var like = $"%{term.Replace("%", string.Empty).Replace("_", string.Empty)}%";
                q = q.Where(x => EF.Functions.ILike(x.CustomerName, like) || EF.Functions.ILike(x.AssetLabel!, like));
            }
        }

        return await q.OrderByDescending(x => x.Number).Take(take).ToListAsync(cancellationToken);
    }

    public Task<ServiceOrder?> GetAsync(Guid id, CancellationToken cancellationToken) => db.Orders.SingleOrDefaultAsync(x => x.Id == id, cancellationToken);

    public Task<ServiceOrder?> GetByQuoteTokenAsync(string token, CancellationToken cancellationToken) => db.Orders.SingleOrDefaultAsync(x => x.QuoteToken == token, cancellationToken);

    public Task<ServiceOrder?> GetByTrackingTokenAsync(string token, CancellationToken cancellationToken) => db.Orders.SingleOrDefaultAsync(x => x.TrackingToken == token, cancellationToken);

    public Task<ServiceOrdersSettings?> GetSettingsAsync(CancellationToken cancellationToken) => db.Settings.FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<ChecklistTemplate>> ListChecklistTemplatesAsync(CancellationToken cancellationToken) => await db.ChecklistTemplates.ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<MaintenanceContract>> ListContractsAsync(CancellationToken cancellationToken) => await db.Contracts.ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<ServiceOrder>> ListWaitingForPartAsync(Guid itemId, CancellationToken cancellationToken) =>
        await db.Orders.Where(o => o.Status == ServiceOrderStatus.WaitingParts && o.PartsArrivedAt == null && o.Items.Any(i => i.ItemId == itemId && !i.Applied)).Take(100).ToListAsync(cancellationToken);

    public Task<int> CountPublicRequestsAsync(string phone, DateTimeOffset since, CancellationToken cancellationToken) =>
        db.Orders.CountAsync(o => o.Source == "public" && (o.CustomerPhone == phone || o.CustomerPhone == "55" + phone || "55" + o.CustomerPhone == phone) && o.OpenedAt >= since, cancellationToken);

    /// <summary>Incremento atômico numa linha por empresa (sem corrida entre aberturas simultâneas).</summary>
    public async Task<long> NextNumberAsync(CancellationToken cancellationToken)
    {
        var tenantId = tenant.RequireTenantId();
        var rows = await db.Database.SqlQuery<long>(
                $"INSERT INTO serviceorders.service_order_counters (id, tenant_id, last, created_at) VALUES ({Guid.CreateVersion7()}, {tenantId}, 1, now()) ON CONFLICT (tenant_id) DO UPDATE SET last = service_order_counters.last + 1, updated_at = now() RETURNING last AS \"Value\"")
            .ToListAsync(cancellationToken);
        return rows[0];
    }

    public void Add<T>(T entity)
        where T : class => db.Add(entity);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}

internal sealed class ServiceOrdersDesignFactory : IDesignTimeDbContextFactory<ServiceOrdersDbContext>
{
    public ServiceOrdersDbContext CreateDbContext(string[] args)
    {
        var services = new ServiceCollection().AddOrbeInfrastructure().BuildServiceProvider();
        var options = new DbContextOptionsBuilder<ServiceOrdersDbContext>()
            .UseNpgsql("Host=localhost;Database=orbe", o => o.MigrationsHistoryTable("__ef_migrations_history", ServiceOrdersModuleInfo.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;
        return new ServiceOrdersDbContext(options, services);
    }
}

public sealed record UpdateServiceOrderRequest(string? Diagnosis, Guid? TechnicianUserId, string? Priority, DateTimeOffset? DueAt);

public sealed record ServiceOrderStageRequest(string Status, string? Note);

public sealed record ServiceOrderItemRequest(Guid ItemId, Guid? VariantId, decimal Quantity, string? OptionGroup, bool? Covered = null);

public sealed record ServiceOrderDecisionRequest(IReadOnlyList<Guid> ApprovedItemIds, string ApprovedBy);

public sealed record DeliverServiceOrderRequest(IReadOnlyList<ServiceOrderPayment>? Payments, bool IssueInvoices = false, string? RecipientDocument = null);

public sealed record WarrantyClaimRequest(string Report);

public sealed record ServiceOrderChecklistRequest(IReadOnlyDictionary<string, string>? Answers, string? SignedBy);

public sealed record CancelServiceOrderRequest(string Reason);

public sealed record PublicQuoteDecisionRequest(int Version, IReadOnlyList<Guid> ApprovedItemIds, string ApproverName);

public sealed class ServiceOrdersModule : IModule, IModuleMigrator
{
    public string Code => ServiceOrdersModuleInfo.Code;

    public bool IsCore => true;

    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<ServiceOrdersDbContext>(ServiceOrdersModuleInfo.Schema, sp => sp.GetRequiredService<IOptions<DatabaseOptions>>().Value.ConnectionString);
        services.AddScoped<IServiceOrderRepository, ServiceOrderRepository>();
        services.AddScoped<WarrantyCheck>();
        services.AddScoped<PartsReservation>();
        services.AddScoped<ServiceOrdersSettingsProvider>();
        services.AddScoped<CustomerNotices>();
        services.AddScoped<ServiceOrderDetails>();
        services.AddHandlersFromAssembly(typeof(IServiceOrderRepository).Assembly);
        if (configuration.GetValue("Outbox:Enabled", true))
        {
            services.AddSingleton<IHostedService, OutboxProcessor<ServiceOrdersDbContext>>();
        }
    }

    public async Task MigrateAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        await services.GetRequiredService<ServiceOrdersDbContext>().Database.MigrateAsync(cancellationToken);

    public void MapEndpoints(IEndpointRouteBuilder api)
    {
        var g = api.MapGroup("/service-orders").WithTags("Service orders");
        const string Read = ServiceOrdersPermissions.OrdersRead;
        const string Write = ServiceOrdersPermissions.OrdersWrite;
        const string Manage = ServiceOrdersPermissions.SettingsManage;

        g.MapGet("/types", async (IDispatcher d, CancellationToken ct) => (await d.Send(new ListServiceOrderTypesQuery(), ct)).ToHttp())
            .RequirePermission(Read).Produces<IReadOnlyList<ServiceOrderTypeDto>>().WithName("ListServiceOrderTypes");
        g.MapPost("/types", async (SaveServiceOrderTypeCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body with { Id = null }, ct)).ToHttp())
            .RequirePermission(Manage).Produces<ServiceOrderTypeDto>().ProducesValidationProblem().WithName("CreateServiceOrderType");
        g.MapPut("/types/{id:guid}", async (Guid id, SaveServiceOrderTypeCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body with { Id = id }, ct)).ToHttp())
            .RequirePermission(Manage).Produces<ServiceOrderTypeDto>().ProducesValidationProblem().WithName("UpdateServiceOrderType");

        g.MapGet("/", async (string? status, Guid? technicianUserId, Guid? customerId, Guid? assetId, string? q, IDispatcher d, CancellationToken ct) => (await d.Send(new SearchServiceOrdersQuery(status, technicianUserId, customerId, assetId, q), ct)).ToHttp())
            .RequirePermission(Read).Produces<IReadOnlyList<ServiceOrderSummaryDto>>().WithName("SearchServiceOrders");
        g.MapPost("/", async (OpenServiceOrderCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body, ct)).ToHttp())
            .RequirePermission(Write).Produces<ServiceOrderDto>().ProducesValidationProblem().WithName("OpenServiceOrder");
        g.MapGet("/{id:guid}", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new GetServiceOrderQuery(id), ct)).ToHttp())
            .RequirePermission(Read).Produces<ServiceOrderDto>().ProducesProblem(StatusCodes.Status404NotFound).WithName("GetServiceOrder");
        g.MapPut("/{id:guid}", async (Guid id, UpdateServiceOrderRequest body, IDispatcher d, CancellationToken ct) => (await d.Send(new UpdateServiceOrderCommand(id, body.Diagnosis, body.TechnicianUserId, body.Priority, body.DueAt), ct)).ToHttp())
            .RequirePermission(Write).Produces<ServiceOrderDto>().ProducesValidationProblem().WithName("UpdateServiceOrder");
        g.MapPost("/{id:guid}/stage", async (Guid id, ServiceOrderStageRequest body, IDispatcher d, CancellationToken ct) => (await d.Send(new ChangeServiceOrderStageCommand(id, body.Status, body.Note), ct)).ToHttp())
            .RequirePermission(Write).Produces<ServiceOrderDto>().ProducesValidationProblem().WithName("ChangeServiceOrderStage");
        g.MapPost("/{id:guid}/items", async (Guid id, ServiceOrderItemRequest body, IDispatcher d, CancellationToken ct) => (await d.Send(new AddServiceOrderItemCommand(id, body.ItemId, body.VariantId, body.Quantity, body.OptionGroup, body.Covered), ct)).ToHttp())
            .RequirePermission(Write).Produces<ServiceOrderDto>().ProducesValidationProblem().WithName("AddServiceOrderItem");
        g.MapDelete("/{id:guid}/items/{itemId:guid}", async (Guid id, Guid itemId, IDispatcher d, CancellationToken ct) => (await d.Send(new RemoveServiceOrderItemCommand(id, itemId), ct)).ToHttp())
            .RequirePermission(Write).Produces<ServiceOrderDto>().WithName("RemoveServiceOrderItem");
        g.MapPost("/{id:guid}/items/{itemId:guid}/apply", async (Guid id, Guid itemId, IDispatcher d, CancellationToken ct) => (await d.Send(new ApplyServiceOrderPartCommand(id, itemId), ct)).ToHttp())
            .RequirePermission(Write).Produces<ServiceOrderDto>().ProducesValidationProblem().WithName("ApplyServiceOrderPart");
        g.MapPost("/{id:guid}/quote", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new SendServiceOrderQuoteCommand(id), ct)).ToHttp())
            .RequirePermission(Write).Produces<ServiceOrderDto>().ProducesValidationProblem().WithName("SendServiceOrderQuote");
        g.MapPost("/{id:guid}/decision", async (Guid id, ServiceOrderDecisionRequest body, IDispatcher d, CancellationToken ct) => (await d.Send(new DecideServiceOrderQuoteCommand(id, body.ApprovedItemIds, body.ApprovedBy), ct)).ToHttp())
            .RequirePermission(Write).Produces<ServiceOrderDto>().ProducesValidationProblem().WithName("DecideServiceOrderQuote");
        g.MapPost("/{id:guid}/deliver", async (Guid id, DeliverServiceOrderRequest body, IDispatcher d, CancellationToken ct) => (await d.Send(new DeliverServiceOrderCommand(id, body.Payments, body.IssueInvoices, body.RecipientDocument), ct)).ToHttp())
            .RequirePermission(Write).Produces<ServiceOrderDto>().ProducesValidationProblem().WithName("DeliverServiceOrder");
        g.MapPost("/{id:guid}/close", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new CloseServiceOrderCommand(id), ct)).ToHttp())
            .RequirePermission(Write).Produces<ServiceOrderDto>().ProducesValidationProblem().WithName("CloseServiceOrder");
        g.MapPost("/{id:guid}/cancel", async (Guid id, CancelServiceOrderRequest body, IDispatcher d, CancellationToken ct) => (await d.Send(new CancelServiceOrderCommand(id, body.Reason), ct)).ToHttp())
            .RequirePermission(Write).Produces<ServiceOrderDto>().ProducesValidationProblem().WithName("CancelServiceOrder");

        g.MapPost("/{id:guid}/warranty-claim", async (Guid id, WarrantyClaimRequest body, IDispatcher d, CancellationToken ct) => (await d.Send(new OpenWarrantyClaimCommand(id, body.Report), ct)).ToHttp())
            .RequirePermission(Write).Produces<ServiceOrderDto>().ProducesValidationProblem().WithName("OpenServiceOrderWarrantyClaim");
        g.MapPost("/{id:guid}/timer/start", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new ServiceOrderTimerCommand(id, true), ct)).ToHttp())
            .RequirePermission(Write).Produces<ServiceOrderDto>().WithName("StartServiceOrderTimer");
        g.MapPost("/{id:guid}/timer/stop", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new ServiceOrderTimerCommand(id, false), ct)).ToHttp())
            .RequirePermission(Write).Produces<ServiceOrderDto>().WithName("StopServiceOrderTimer");
        g.MapPut("/{id:guid}/checklists/{templateId:guid}", async (Guid id, Guid templateId, ServiceOrderChecklistRequest body, IDispatcher d, CancellationToken ct) => (await d.Send(new SaveServiceOrderChecklistCommand(id, templateId, body.Answers, body.SignedBy), ct)).ToHttp())
            .RequirePermission(Write).Produces<ServiceOrderDto>().ProducesValidationProblem().WithName("SaveServiceOrderChecklist");

        g.MapGet("/checklist-templates", async (IDispatcher d, CancellationToken ct) => (await d.Send(new ListChecklistTemplatesQuery(), ct)).ToHttp())
            .RequirePermission(Read).Produces<IReadOnlyList<ChecklistTemplateDto>>().WithName("ListChecklistTemplates");
        g.MapPost("/checklist-templates", async (SaveChecklistTemplateCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body with { Id = null }, ct)).ToHttp())
            .RequirePermission(Manage).Produces<ChecklistTemplateDto>().ProducesValidationProblem().WithName("CreateChecklistTemplate");
        g.MapPut("/checklist-templates/{id:guid}", async (Guid id, SaveChecklistTemplateCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body with { Id = id }, ct)).ToHttp())
            .RequirePermission(Manage).Produces<ChecklistTemplateDto>().ProducesValidationProblem().WithName("UpdateChecklistTemplate");

        g.MapGet("/settings", async (IDispatcher d, CancellationToken ct) => (await d.Send(new GetServiceOrdersSettingsQuery(), ct)).ToHttp())
            .RequirePermission(Read).Produces<ServiceOrdersSettingsDto>().WithName("GetServiceOrdersSettings");
        g.MapPut("/settings", async (UpdateServiceOrdersSettingsCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body, ct)).ToHttp())
            .RequirePermission(Manage).Produces<ServiceOrdersSettingsDto>().ProducesValidationProblem().WithName("UpdateServiceOrdersSettings");
        g.MapPost("/storage-notices", async (IDispatcher d, CancellationToken ct) => (await d.Send(new SendStorageNoticesCommand(), ct)).ToHttp())
            .RequirePermission(Write).Produces<int>().WithName("SendServiceOrderStorageNotices");

        g.MapGet("/contracts", async (IDispatcher d, CancellationToken ct) => (await d.Send(new ListMaintenanceContractsQuery(), ct)).ToHttp())
            .RequirePermission(Read).Produces<IReadOnlyList<MaintenanceContractDto>>().WithName("ListMaintenanceContracts");
        g.MapPost("/contracts", async (SaveMaintenanceContractCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body with { Id = null }, ct)).ToHttp())
            .RequirePermission(Manage).Produces<MaintenanceContractDto>().ProducesValidationProblem().WithName("CreateMaintenanceContract");
        g.MapPut("/contracts/{id:guid}", async (Guid id, SaveMaintenanceContractCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body with { Id = id }, ct)).ToHttp())
            .RequirePermission(Manage).Produces<MaintenanceContractDto>().ProducesValidationProblem().WithName("UpdateMaintenanceContract");
        g.MapPost("/contracts/generate", async (IDispatcher d, CancellationToken ct) => (await d.Send(new GenerateContractOrdersCommand(), ct)).ToHttp())
            .RequirePermission(Write).Produces<int>().WithName("GenerateContractServiceOrders");

        // Público: empresa pelo domínio; orçamento e acompanhamento pelos links secretos.
        var pub = api.MapGroup("/public/service-orders").WithTags("Service orders - Public").AllowAnonymous();
        pub.MapGet("/quotes/{token}", async (string token, IDispatcher d, CancellationToken ct) => (await d.Send(new GetPublicQuoteQuery(token), ct)).ToHttp())
            .Produces<PublicQuoteDto>().ProducesProblem(StatusCodes.Status404NotFound).WithName("GetPublicServiceOrderQuote");
        pub.MapPost("/quotes/{token}/decision", async (string token, PublicQuoteDecisionRequest body, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new DecidePublicQuoteCommand(token, body.Version, body.ApprovedItemIds, body.ApproverName), ct)) is { IsFailure: true } failed ? ResultExtensions.Problem(failed.Error) : Results.NoContent())
            .Produces(StatusCodes.Status204NoContent).ProducesValidationProblem().WithName("DecidePublicServiceOrderQuote");
        pub.MapGet("/tracking/{token}", async (string token, IDispatcher d, CancellationToken ct) => (await d.Send(new GetPublicTrackingQuery(token), ct)).ToHttp())
            .Produces<PublicTrackingDto>().ProducesProblem(StatusCodes.Status404NotFound).WithName("GetPublicServiceOrderTracking");
        pub.MapPost("/requests", async (PlacePublicServiceRequestCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body, ct)).ToHttp())
            .Produces<PublicServiceRequestResultDto>().ProducesValidationProblem().WithName("PlacePublicServiceRequest");
    }
}
