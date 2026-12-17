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
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Mawi.Application;
using Mawi.Application.Abstractions;
using Mawi.Application.Messaging;
using Mawi.Infrastructure;
using Mawi.Infrastructure.Outbox;
using Mawi.Infrastructure.Persistence;
using Mawi.Modules.Catalog.Contracts;
using Mawi.Modules.Foodservice.Application;
using Mawi.Modules.Foodservice.Contracts;
using Mawi.Modules.Foodservice.Domain;
using Mawi.SharedKernel.Time;
using Mawi.Web.Auth;
using Mawi.Web.Http;
using Mawi.Web.Modules;

namespace Mawi.Modules.Foodservice.Infrastructure;

// ============================================================
// Persistência
// ============================================================

public sealed class FoodserviceDbContext(DbContextOptions<FoodserviceDbContext> options, IServiceProvider services)
    : ModuleDbContext(options, services)
{
    public override string Schema => FoodserviceModuleInfo.Schema;

    public DbSet<FoodserviceSettings> Settings => Set<FoodserviceSettings>();

    public DbSet<MenuPeriod> MenuPeriods => Set<MenuPeriod>();

    public DbSet<DeliveryArea> DeliveryAreas => Set<DeliveryArea>();

    public DbSet<FoodOrder> Orders => Set<FoodOrder>();

    public DbSet<Courier> Couriers => Set<Courier>();

    public DbSet<CourierSettlement> Settlements => Set<CourierSettlement>();

    /// <summary>Índice global sem RLS (ADR-008): só ids e o horário do aviso.</summary>
    public DbSet<PendingAcceptance> PendingAcceptances => Set<PendingAcceptance>();

    public DbSet<DiningSettings> DiningSettings => Set<DiningSettings>();

    public DbSet<DiningArea> DiningAreas => Set<DiningArea>();

    public DbSet<DiningTable> DiningTables => Set<DiningTable>();

    public DbSet<Tab> Tabs => Set<Tab>();

    public DbSet<KitchenStation> KitchenStations => Set<KitchenStation>();

    public DbSet<KitchenTicket> KitchenTickets => Set<KitchenTicket>();

    public DbSet<PreorderProduct> PreorderProducts => Set<PreorderProduct>();

    public DbSet<Preorder> Preorders => Set<Preorder>();

    public DbSet<Recipe> Recipes => Set<Recipe>();

    public DbSet<RecipeConsumption> RecipeConsumptions => Set<RecipeConsumption>();

    protected override void BeforeConfigurations(ModelBuilder modelBuilder)
    {
        modelBuilder.Ignore<OpeningHours>();
        modelBuilder.Ignore<GeoPoint>();
        modelBuilder.Ignore<FoodOrderLine>();
        modelBuilder.Ignore<FoodOrderStatusChange>();
        modelBuilder.Ignore<FoodAddress>();
        modelBuilder.Ignore<TabItem>();
        modelBuilder.Ignore<TabPayment>();
        modelBuilder.Ignore<TabModifier>();
        modelBuilder.Ignore<KitchenTicketItem>();
        modelBuilder.Ignore<PreorderLine>();
        modelBuilder.Ignore<PreorderPayment>();
        modelBuilder.Ignore<RecipeIngredient>();
    }
}

internal sealed class FoodserviceSettingsConfiguration : IEntityTypeConfiguration<FoodserviceSettings>
{
    public void Configure(EntityTypeBuilder<FoodserviceSettings> b)
    {
        b.ToTable("settings");
        b.HasKey(x => x.Id);
        b.Property(x => x.AcceptanceMode).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.PauseMessage).HasMaxLength(200);
        b.Property(x => x.MinimumOrder).HasPrecision(18, 2);
        b.Property(x => x.AlertPhone).HasMaxLength(20);
        b.Property(x => x.AlertEmail).HasMaxLength(150);
        b.Ignore(x => x.Hours);
        b.Property<List<OpeningHours>>("_hours").HasColumnName("hours").HasJsonConversion();
        b.HasIndex(x => x.TenantId).IsUnique().HasDatabaseName("ux_settings_tenant");
    }
}

internal sealed class MenuPeriodConfiguration : IEntityTypeConfiguration<MenuPeriod>
{
    public void Configure(EntityTypeBuilder<MenuPeriod> b)
    {
        b.ToTable("menu_periods");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(80);
        b.Ignore(x => x.Days);
        b.Ignore(x => x.CategoryIds);
        b.Property<List<DayOfWeek>>("_days").HasColumnName("days").HasJsonConversion();
        b.PrimitiveCollection<List<Guid>>("_categoryIds").HasColumnName("category_ids");
    }
}

internal sealed class DeliveryAreaConfiguration : IEntityTypeConfiguration<DeliveryArea>
{
    public void Configure(EntityTypeBuilder<DeliveryArea> b)
    {
        b.ToTable("delivery_areas");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(80);
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Fee).HasPrecision(18, 2);
        b.Property(x => x.MinimumOrder).HasPrecision(18, 2);
        b.Property(x => x.MinKm).HasPrecision(8, 2);
        b.Property(x => x.MaxKm).HasPrecision(8, 2);
        b.Ignore(x => x.Districts);
        b.Ignore(x => x.Polygon);
        b.PrimitiveCollection<List<string>>("_districts").HasColumnName("districts");
        b.Property<List<GeoPoint>>("_polygon").HasColumnName("polygon").HasJsonConversion();
    }
}

internal sealed class FoodOrderConfiguration : IEntityTypeConfiguration<FoodOrder>
{
    public void Configure(EntityTypeBuilder<FoodOrder> b)
    {
        b.ToTable("orders");
        b.HasKey(x => x.Id);
        b.Property(x => x.Token).HasMaxLength(32);
        b.Property(x => x.Type).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.PaymentMethod).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.ChangeFor).HasPrecision(18, 2);
        b.Property(x => x.CustomerName).HasMaxLength(120);
        b.Property(x => x.CustomerPhone).HasMaxLength(20);
        b.Property(x => x.AreaName).HasMaxLength(80);
        b.Property(x => x.ItemsTotal).HasPrecision(18, 2);
        b.Property(x => x.DeliveryFee).HasPrecision(18, 2);
        b.Property(x => x.Discount).HasPrecision(18, 2);
        b.Property(x => x.Total).HasPrecision(18, 2);
        b.Property(x => x.Notes).HasMaxLength(500);
        b.Property(x => x.PixCode).HasMaxLength(1000);
        b.Property(x => x.CancelReason).HasMaxLength(300);
        b.Property(x => x.CourierName).HasMaxLength(80);
        b.Property(x => x.ClientKey).HasMaxLength(80);
        b.Property(x => x.Address).HasColumnName("address").HasConversion(
            v => v == null ? null : System.Text.Json.JsonSerializer.Serialize(v, (System.Text.Json.JsonSerializerOptions?)null),
            v => v == null ? null : System.Text.Json.JsonSerializer.Deserialize<FoodAddress>(v, (System.Text.Json.JsonSerializerOptions?)null))
            .HasColumnType("jsonb");
        b.Ignore(x => x.Lines);
        b.Ignore(x => x.History);
        b.Property<List<FoodOrderLine>>("_lines").HasColumnName("lines").HasJsonConversion();
        b.Property<List<FoodOrderStatusChange>>("_history").HasColumnName("history").HasJsonConversion();
        b.HasIndex(x => new { x.TenantId, x.Token }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.OrderId }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.ClientKey }).IsUnique().HasFilter("client_key IS NOT NULL");
        b.HasIndex(x => new { x.TenantId, x.Status, x.PlacedAt });
        b.HasIndex(x => new { x.TenantId, x.CourierId });
    }
}

internal sealed class CourierConfiguration : IEntityTypeConfiguration<Courier>
{
    public void Configure(EntityTypeBuilder<Courier> b)
    {
        b.ToTable("couriers");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(80);
        b.Property(x => x.Phone).HasMaxLength(20);
        b.Property(x => x.Vehicle).HasMaxLength(60);
        b.HasIndex(x => new { x.TenantId, x.UserId }).IsUnique().HasFilter("user_id IS NOT NULL");
    }
}

internal sealed class CourierSettlementConfiguration : IEntityTypeConfiguration<CourierSettlement>
{
    public void Configure(EntityTypeBuilder<CourierSettlement> b)
    {
        b.ToTable("courier_settlements");
        b.HasKey(x => x.Id);
        b.Property(x => x.CourierName).HasMaxLength(80);
        b.Property(x => x.FeesTotal).HasPrecision(18, 2);
        b.Property(x => x.CashCollected).HasPrecision(18, 2);
        b.Property(x => x.Balance).HasPrecision(18, 2);
        b.Property(x => x.Notes).HasMaxLength(300);
        b.Ignore(x => x.OrderIds);
        b.PrimitiveCollection<List<Guid>>("_orderIds").HasColumnName("order_ids");
        b.HasIndex(x => new { x.TenantId, x.CourierId });
    }
}

internal sealed class PendingAcceptanceConfiguration : IEntityTypeConfiguration<PendingAcceptance>
{
    public void Configure(EntityTypeBuilder<PendingAcceptance> b)
    {
        b.ToTable("pending_acceptances");
        b.HasKey(x => x.FoodOrderId);
        b.HasIndex(x => x.DueAt);
    }
}

internal sealed class FoodserviceRepository(FoodserviceDbContext db, ITenantContext tenant) : IFoodserviceRepository
{
    public Task<FoodserviceSettings?> GetSettingsAsync(CancellationToken cancellationToken) => db.Settings.FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<MenuPeriod>> ListPeriodsAsync(CancellationToken cancellationToken) => await db.MenuPeriods.ToListAsync(cancellationToken);

    public Task<MenuPeriod?> GetPeriodAsync(Guid id, CancellationToken cancellationToken) => db.MenuPeriods.SingleOrDefaultAsync(x => x.Id == id, cancellationToken);

    public async Task<IReadOnlyList<DeliveryArea>> ListAreasAsync(CancellationToken cancellationToken) => await db.DeliveryAreas.ToListAsync(cancellationToken);

    public Task<DeliveryArea?> GetAreaAsync(Guid id, CancellationToken cancellationToken) => db.DeliveryAreas.SingleOrDefaultAsync(x => x.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Courier>> ListCouriersAsync(CancellationToken cancellationToken) => await db.Couriers.ToListAsync(cancellationToken);

    public Task<Courier?> GetCourierAsync(Guid id, CancellationToken cancellationToken) => db.Couriers.SingleOrDefaultAsync(x => x.Id == id, cancellationToken);

    public Task<Courier?> GetCourierByUserAsync(Guid userId, CancellationToken cancellationToken) => db.Couriers.SingleOrDefaultAsync(x => x.UserId == userId && x.IsActive, cancellationToken);

    public Task<FoodOrder?> GetOrderAsync(Guid id, CancellationToken cancellationToken) => db.Orders.SingleOrDefaultAsync(x => x.Id == id, cancellationToken);

    public Task<FoodOrder?> GetOrderByTokenAsync(string token, CancellationToken cancellationToken) => db.Orders.SingleOrDefaultAsync(x => x.Token == token, cancellationToken);

    public Task<FoodOrder?> GetOrderBySalesOrderAsync(Guid salesOrderId, CancellationToken cancellationToken) => db.Orders.SingleOrDefaultAsync(x => x.OrderId == salesOrderId, cancellationToken);

    public Task<FoodOrder?> GetOrderByClientKeyAsync(string clientKey, CancellationToken cancellationToken) => db.Orders.SingleOrDefaultAsync(x => x.ClientKey == clientKey, cancellationToken);

    public async Task<IReadOnlyList<FoodOrder>> ListOrdersAsync(IReadOnlyCollection<FoodOrderStatus>? statuses, DateTimeOffset? fromUtc, DateTimeOffset? toUtc, CancellationToken cancellationToken)
    {
        var query = db.Orders.AsQueryable();
        if (statuses is { Count: > 0 })
        {
            query = query.Where(x => statuses.Contains(x.Status));
        }

        if (fromUtc is { } from)
        {
            var f = from.ToUniversalTime();
            query = query.Where(x => x.PlacedAt >= f);
        }

        if (toUtc is { } to)
        {
            var t = to.ToUniversalTime();
            query = query.Where(x => x.PlacedAt < t);
        }

        return await query.OrderBy(x => x.PlacedAt).Take(500).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<FoodOrder>> ListCourierOrdersAsync(Guid courierId, CancellationToken cancellationToken) =>
        await db.Orders.Where(x => x.CourierId == courierId && (x.SettlementId == null || x.Status != FoodOrderStatus.Completed)).OrderBy(x => x.PlacedAt).Take(500).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<CourierSettlement>> ListSettlementsAsync(Guid? courierId, CancellationToken cancellationToken) =>
        await db.Settlements.Where(x => courierId == null || x.CourierId == courierId).ToListAsync(cancellationToken);

    public void Add<T>(T entity)
        where T : class => db.Add(entity);

    public void Remove<T>(T entity)
        where T : class => db.Remove(entity);

    public async Task AddPendingAcceptanceAsync(PendingAcceptance pending, CancellationToken cancellationToken)
    {
        if (!await db.PendingAcceptances.AnyAsync(x => x.FoodOrderId == pending.FoodOrderId, cancellationToken))
        {
            db.PendingAcceptances.Add(pending);
        }
    }

    public async Task RemovePendingAcceptanceAsync(Guid foodOrderId, CancellationToken cancellationToken)
    {
        var tenantId = tenant.TenantId ?? Guid.Empty;
        var existing = await db.PendingAcceptances.Where(x => x.FoodOrderId == foodOrderId && x.TenantId == tenantId).ToListAsync(cancellationToken);
        db.PendingAcceptances.RemoveRange(existing);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}

internal sealed class PendingAcceptanceIndex(FoodserviceDbContext db) : IPendingAcceptanceIndex
{
    public async Task<IReadOnlyList<PendingAcceptance>> DueAsync(DateTimeOffset now, int take, CancellationToken cancellationToken)
    {
        var utc = now.ToUniversalTime();
        return await db.PendingAcceptances.AsNoTracking().Where(x => x.DueAt <= utc).OrderBy(x => x.DueAt).Take(take).ToListAsync(cancellationToken);
    }
}

/// <summary>Cache de 60 s do cardápio por empresa (os pedidos sempre recalculam preço e disponibilidade no servidor).</summary>
internal sealed class MemoryMenuCache(IMemoryCache cache) : IMenuCache
{
    public async Task<CatalogMenu> GetAsync(Guid tenantId, Func<Task<CatalogMenu>> factory, CancellationToken cancellationToken)
    {
        var key = $"foodservice:menu:{tenantId}";
        if (cache.TryGetValue(key, out CatalogMenu? menu) && menu is not null)
        {
            return menu;
        }

        menu = await factory();
        cache.Set(key, menu, TimeSpan.FromSeconds(60));
        return menu;
    }

    public void Invalidate(Guid tenantId) => cache.Remove($"foodservice:menu:{tenantId}");
}

/// <summary>
/// Geocodificador SIMULADO (desenvolvimento e demonstração): não chama nenhum serviço externo.
/// Gera um ponto determinístico a até ~8 km da unidade a partir do CEP e do número, para as faixas por raio
/// funcionarem nas demonstrações. Em produção, troque por um adaptador de mapas (ex.: Nominatim/Google) atrás de <see cref="IGeocoder"/>.
/// </summary>
internal sealed class SimulatedGeocoder : IGeocoder
{
    public Task<GeoPoint?> GeocodeAsync(FoodAddress address, GeoPoint? origin, CancellationToken cancellationToken)
    {
        if (origin is null)
        {
            return Task.FromResult<GeoPoint?>(null);
        }

        var seed = $"{address.PostalCode}|{address.Number}".Aggregate(17, (h, c) => unchecked((h * 31) + c));
        var random = new Random(seed);
        var km = 0.5 + (random.NextDouble() * 7.5);
        var bearing = random.NextDouble() * 360;
        return Task.FromResult<GeoPoint?>(origin.Offset(km, bearing));
    }
}

/// <summary>RN-FOOD-03: a cada 20 s procura pedidos em "Novos" além do tempo e dispara o alerta (um por pedido).</summary>
public sealed class UnacceptedOrdersBackgroundService(IServiceScopeFactory scopeFactory, ILogger<UnacceptedOrdersBackgroundService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(20);

    public static async Task<int> RunOnceAsync(IServiceScopeFactory scopeFactory, CancellationToken cancellationToken)
    {
        IReadOnlyList<PendingAcceptance> due;
        await using (var scope = scopeFactory.CreateAsyncScope())
        {
            var now = scope.ServiceProvider.GetRequiredService<IClock>().UtcNow;
            due = await scope.ServiceProvider.GetRequiredService<IPendingAcceptanceIndex>().DueAsync(now, 100, cancellationToken);
        }

        foreach (var item in due)
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<ITenantContextSetter>().SetTenant(item.TenantId);
            await scope.ServiceProvider.GetRequiredService<IDispatcher>().Send(new ProcessUnacceptedOrderCommand(item.FoodOrderId), cancellationToken);
        }

        return due.Count;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(Interval, stoppingToken);
                await RunOnceAsync(scopeFactory, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Falha ao verificar pedidos sem aceite.");
            }
        }
    }
}

/// <summary>Fábrica usada pelo "dotnet ef migrations add".</summary>
internal sealed class FoodserviceDbContextDesignFactory : IDesignTimeDbContextFactory<FoodserviceDbContext>
{
    public FoodserviceDbContext CreateDbContext(string[] args)
    {
        var services = new ServiceCollection().AddMawiInfrastructure().BuildServiceProvider();
        var options = new DbContextOptionsBuilder<FoodserviceDbContext>()
            .UseNpgsql("Host=localhost;Database=mawi", o => o.MigrationsHistoryTable("__ef_migrations_history", FoodserviceModuleInfo.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;
        return new FoodserviceDbContext(options, services);
    }
}

// ============================================================
// Módulo e endpoints
// ============================================================

public sealed class FoodserviceModule : IModule, IModuleMigrator
{
    public string Code => FoodserviceModuleInfo.Code;

    public bool IsCore => true;

    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<FoodserviceDbContext>(
            FoodserviceModuleInfo.Schema,
            sp => sp.GetRequiredService<IOptions<DatabaseOptions>>().Value.ConnectionString);
        services.AddMemoryCache();
        services.AddScoped<IFoodserviceRepository, FoodserviceRepository>();
        services.AddScoped<IPendingAcceptanceIndex, PendingAcceptanceIndex>();
        services.AddSingleton<IMenuCache, MemoryMenuCache>();
        services.AddSingleton<IGeocoder, SimulatedGeocoder>();
        services.AddScoped<SettingsProvider>();
        services.AddScoped<MenuReader>();
        services.AddScoped<DeliveryQuoter>();
        services.AddScoped<MenuOrderCalculator>();
        services.AddScoped<FoodOrderEvents>();
        services.AddScoped<FoodOrderWorkflow>();
        services.AddScoped<IDiningRepository, DiningRepository>();
        services.AddScoped<DiningSettingsProvider>();
        services.AddScoped<TabPricer>();
        services.AddScoped<KitchenDispatcher>();
        services.AddScoped<IPreorderRepository, PreorderRepository>();
        services.AddScoped<PreorderCapacity>();
        services.AddScoped<IRecipeRepository, RecipeRepository>();
        services.AddScoped<RecipeCosting>();
        services.AddHandlersFromAssembly(typeof(IFoodserviceRepository).Assembly);
        if (configuration.GetValue("Outbox:Enabled", true))
        {
            services.AddSingleton<IHostedService, OutboxProcessor<FoodserviceDbContext>>();
            services.AddHostedService<UnacceptedOrdersBackgroundService>();
        }
    }

    public async Task MigrateAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        await services.GetRequiredService<FoodserviceDbContext>().Database.MigrateAsync(cancellationToken);

    public void MapEndpoints(IEndpointRouteBuilder api)
    {
        MapPublic(api);
        DiningEndpoints.Map(api);
        PreorderEndpoints.Map(api);
        RecipeEndpoints.Map(api);

        var fs = api.MapGroup("/foodservice").WithTags("Foodservice");

        // Configurações (F5-BE-01)
        fs.MapGet("/settings", async (IDispatcher d, CancellationToken ct) => (await d.Send(new GetFoodserviceSettingsQuery(), ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.SettingsManage).Produces<FoodserviceSettingsDto>().WithName("GetFoodserviceSettings");
        fs.MapPut("/settings", async (SaveFoodserviceSettingsCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body, ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.SettingsManage).Produces<FoodserviceSettingsDto>().ProducesValidationProblem().WithName("SaveFoodserviceSettings");
        fs.MapGet("/operation", async (IDispatcher d, CancellationToken ct) => (await d.Send(new GetFoodserviceSettingsQuery(), ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.OrdersRead).Produces<FoodserviceSettingsDto>().WithName("GetFoodserviceOperation");
        fs.MapPut("/operation", async (SetFoodserviceOperationCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body, ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.OrdersManage).Produces<FoodserviceSettingsDto>().ProducesValidationProblem().WithName("SetFoodserviceOperation");

        // Cardápio por horário (F5-BE-02)
        fs.MapGet("/menu-periods", async (IDispatcher d, CancellationToken ct) => (await d.Send(new ListMenuPeriodsQuery(), ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.MenuManage).Produces<IReadOnlyList<MenuPeriodDto>>().WithName("ListMenuPeriods");
        fs.MapPost("/menu-periods", async (SaveMenuPeriodCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body with { Id = null }, ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.MenuManage).Produces<MenuPeriodDto>().ProducesValidationProblem().WithName("CreateMenuPeriod");
        fs.MapPut("/menu-periods/{id:guid}", async (Guid id, SaveMenuPeriodCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body with { Id = id }, ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.MenuManage).Produces<MenuPeriodDto>().ProducesValidationProblem().WithName("UpdateMenuPeriod");
        fs.MapDelete("/menu-periods/{id:guid}", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new DeleteMenuPeriodCommand(id), ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.MenuManage).Produces(StatusCodes.Status204NoContent).WithName("DeleteMenuPeriod");

        // Áreas de entrega (F5-BE-05)
        fs.MapGet("/delivery-areas", async (IDispatcher d, CancellationToken ct) => (await d.Send(new ListDeliveryAreasQuery(), ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.DeliveryManage).Produces<IReadOnlyList<DeliveryAreaDto>>().WithName("ListDeliveryAreas");
        fs.MapPost("/delivery-areas", async (SaveDeliveryAreaCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body with { Id = null }, ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.DeliveryManage).Produces<DeliveryAreaDto>().ProducesValidationProblem().WithName("CreateDeliveryArea");
        fs.MapPut("/delivery-areas/{id:guid}", async (Guid id, SaveDeliveryAreaCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body with { Id = id }, ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.DeliveryManage).Produces<DeliveryAreaDto>().ProducesValidationProblem().WithName("UpdateDeliveryArea");
        fs.MapDelete("/delivery-areas/{id:guid}", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new DeleteDeliveryAreaCommand(id), ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.DeliveryManage).Produces(StatusCodes.Status204NoContent).WithName("DeleteDeliveryArea");

        // Entregadores e acerto (F5-BE-08)
        fs.MapGet("/couriers", async (IDispatcher d, CancellationToken ct) => (await d.Send(new ListCouriersQuery(), ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.OrdersRead).Produces<IReadOnlyList<CourierDto>>().WithName("ListCouriers");
        fs.MapPost("/couriers", async (SaveCourierCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body with { Id = null }, ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.DeliveryManage).Produces<CourierDto>().ProducesValidationProblem().WithName("CreateCourier");
        fs.MapPut("/couriers/{id:guid}", async (Guid id, SaveCourierCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body with { Id = id }, ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.DeliveryManage).Produces<CourierDto>().ProducesValidationProblem().WithName("UpdateCourier");
        fs.MapGet("/couriers/{id:guid}/settlement", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new GetCourierSettlementPreviewQuery(id), ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.DeliveryManage).Produces<CourierSettlementPreviewDto>().WithName("GetCourierSettlementPreview");
        fs.MapPost("/couriers/{id:guid}/settle", async (Guid id, SettleCourierRequest? body, IDispatcher d, CancellationToken ct) => (await d.Send(new SettleCourierCommand(id, body?.Notes), ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.DeliveryManage).Produces<CourierSettlementDto>().ProducesValidationProblem().WithName("SettleCourier");
        fs.MapGet("/courier-settlements", async (Guid? courierId, IDispatcher d, CancellationToken ct) => (await d.Send(new ListCourierSettlementsQuery(courierId), ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.DeliveryManage).Produces<IReadOnlyList<CourierSettlementDto>>().WithName("ListCourierSettlements");

        // Painel de pedidos (F5-BE-07)
        fs.MapGet("/orders", async (string? scope, DateOnly? date, IDispatcher d, CancellationToken ct) => (await d.Send(new ListFoodOrdersQuery(scope, date), ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.OrdersRead).Produces<IReadOnlyList<FoodOrderDto>>().WithName("ListFoodOrders");
        fs.MapGet("/orders/{id:guid}", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new GetFoodOrderQuery(id), ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.OrdersRead).Produces<FoodOrderDto>().ProducesProblem(StatusCodes.Status404NotFound).WithName("GetFoodOrder");
        MapAction(fs, "accept", FoodOrderAction.Accept, "AcceptFoodOrder");
        MapAction(fs, "ready", FoodOrderAction.Ready, "MarkFoodOrderReady");
        MapAction(fs, "dispatch", FoodOrderAction.Dispatch, "DispatchFoodOrder");
        MapAction(fs, "complete", FoodOrderAction.Complete, "CompleteFoodOrder");
        fs.MapPost("/orders/{id:guid}/reject", async (Guid id, FoodOrderReasonRequest body, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new ChangeFoodOrderCommand(id, FoodOrderAction.Reject, body.Reason), ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.OrdersManage).Produces<FoodOrderDto>().ProducesValidationProblem().WithName("RejectFoodOrder");
        fs.MapPost("/orders/{id:guid}/cancel", async (Guid id, FoodOrderReasonRequest body, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new ChangeFoodOrderCommand(id, FoodOrderAction.Cancel, body.Reason), ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.OrdersManage).Produces<FoodOrderDto>().ProducesValidationProblem().WithName("CancelFoodOrder");
        fs.MapPost("/orders/{id:guid}/assign-courier", async (Guid id, AssignCourierRequest body, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new ChangeFoodOrderCommand(id, FoodOrderAction.AssignCourier, null, body.CourierId), ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.OrdersManage).Produces<FoodOrderDto>().ProducesValidationProblem().WithName("AssignFoodOrderCourier");

        // App do entregador: só as entregas do entregador vinculado ao usuário logado.
        fs.MapGet("/my-deliveries/me", async (ICurrentUser user, IDispatcher d, CancellationToken ct) =>
                user.UserId is { } uid ? (await d.Send(new ResolveCourierQuery(uid), ct)).ToHttp() : Results.Unauthorized())
            .RequirePermission(FoodservicePermissions.DeliveriesOwn).Produces<CourierDto>().WithName("GetMyCourierProfile");
        fs.MapGet("/my-deliveries", async (ICurrentUser user, IDispatcher d, CancellationToken ct) =>
                user.UserId is { } uid ? (await d.Send(new ListMyDeliveriesQuery(uid), ct)).ToHttp() : Results.Unauthorized())
            .RequirePermission(FoodservicePermissions.DeliveriesOwn).Produces<IReadOnlyList<FoodOrderDto>>().WithName("ListMyDeliveries");
        fs.MapPost("/my-deliveries/{id:guid}/dispatch", (Guid id, ICurrentUser user, IDispatcher d, CancellationToken ct) => OwnAction(id, FoodOrderAction.Dispatch, user, d, ct))
            .RequirePermission(FoodservicePermissions.DeliveriesOwn).Produces<FoodOrderDto>().WithName("DispatchMyDelivery");
        fs.MapPost("/my-deliveries/{id:guid}/complete", (Guid id, ICurrentUser user, IDispatcher d, CancellationToken ct) => OwnAction(id, FoodOrderAction.Complete, user, d, ct))
            .RequirePermission(FoodservicePermissions.DeliveriesOwn).Produces<FoodOrderDto>().WithName("CompleteMyDelivery");
    }

    private static async Task<IResult> OwnAction(Guid id, FoodOrderAction action, ICurrentUser user, IDispatcher d, CancellationToken ct)
    {
        if (user.UserId is not { } uid)
        {
            return Results.Unauthorized();
        }

        var courier = await d.Send(new ResolveCourierQuery(uid), ct);
        if (courier.IsFailure)
        {
            return courier.ToHttp();
        }

        return (await d.Send(new ChangeFoodOrderCommand(id, action, null, null, courier.Value.Id), ct)).ToHttp();
    }

    private static void MapAction(RouteGroupBuilder fs, string path, FoodOrderAction action, string name) =>
        fs.MapPost($"/orders/{{id:guid}}/{path}", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new ChangeFoodOrderCommand(id, action), ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.OrdersManage).Produces<FoodOrderDto>().ProducesValidationProblem().WithName(name);

    /// <summary>Rotas públicas: a empresa vem do domínio (TenantResolutionMiddleware), nunca do corpo.</summary>
    private static void MapPublic(IEndpointRouteBuilder api)
    {
        var pub = api.MapGroup("/public/menu").WithTags("Foodservice - Public").AllowAnonymous();
        pub.MapGet("/", async (IDispatcher d, CancellationToken ct) => (await d.Send(new GetPublicMenuQuery(), ct)).ToHttp())
            .Produces<PublicMenuDto>().ProducesProblem(StatusCodes.Status404NotFound).WithName("GetPublicMenu");
        pub.MapPost("/orders/preview", async (PreviewMenuOrderQuery body, IDispatcher d, CancellationToken ct) => (await d.Send(body, ct)).ToHttp())
            .Produces<MenuOrderPreviewDto>().ProducesValidationProblem().WithName("PreviewMenuOrder");
        pub.MapPost("/orders", async (PlaceMenuOrderCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body, ct)).ToHttp())
            .Produces<MenuOrderPlacedDto>().ProducesValidationProblem().WithName("PlaceMenuOrder");
        pub.MapGet("/orders/{token}", async (string token, IDispatcher d, CancellationToken ct) => (await d.Send(new GetPublicOrderQuery(token), ct)).ToHttp())
            .Produces<PublicOrderTrackingDto>().ProducesProblem(StatusCodes.Status404NotFound).WithName("GetPublicMenuOrder");

        api.MapPost("/public/delivery/fee", async (QuoteDeliveryFeeQuery body, IDispatcher d, CancellationToken ct) => (await d.Send(body, ct)).ToHttp())
            .WithTags("Foodservice - Public").AllowAnonymous().Produces<DeliveryQuoteDto>().ProducesValidationProblem().WithName("QuoteDeliveryFee");
    }
}

public sealed record FoodOrderReasonRequest(string Reason);

public sealed record AssignCourierRequest(Guid CourierId);

public sealed record SettleCourierRequest(string? Notes);
