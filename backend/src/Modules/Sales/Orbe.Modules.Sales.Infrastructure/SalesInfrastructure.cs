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
using Orbe.Application.Messaging;
using Orbe.Application.Pagination;
using Orbe.Infrastructure;
using Orbe.Infrastructure.Outbox;
using Orbe.Infrastructure.Persistence;
using Orbe.Modules.Sales.Application;
using Orbe.Modules.Sales.Contracts;
using Orbe.Modules.Sales.Domain;
using Orbe.SharedKernel.Results;
using Orbe.Web.Auth;
using Orbe.Web.Http;
using Orbe.Web.Modules;

namespace Orbe.Modules.Sales.Infrastructure;

public sealed class SalesDbContext(DbContextOptions<SalesDbContext> options, IServiceProvider services) : ModuleDbContext(options, services)
{
    public override string Schema => SalesModuleInfo.Schema;

    public DbSet<Order> Orders => Set<Order>();

    public DbSet<OrderSequence> Sequences => Set<OrderSequence>();

    public DbSet<Quote> Quotes => Set<Quote>();

    public DbSet<Coupon> Coupons => Set<Coupon>();

    public DbSet<Return> Returns => Set<Return>();

    public DbSet<CustomerStoreCredit> StoreCredits => Set<CustomerStoreCredit>();

    protected override void BeforeConfigurations(ModelBuilder modelBuilder)
    {
        modelBuilder.Ignore<OrderFee>();
        modelBuilder.Ignore<OrderPayment>();
        modelBuilder.Ignore<StatusChange>();
        modelBuilder.Ignore<QuoteLine>();
        modelBuilder.Ignore<OrderKitComponent>();
        modelBuilder.Ignore<OrderLineModifier>();
        modelBuilder.Ignore<StoreCreditTransaction>();
    }
}

internal sealed class OrderConfiguration : IEntityTypeConfiguration<Order>
{
    public void Configure(EntityTypeBuilder<Order> b)
    {
        b.ToTable("orders");
        b.HasKey(x => x.Id);
        b.Property(x => x.Channel).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.ServiceType).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.PaymentStatus).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.CustomerName).HasMaxLength(160);
        b.Property(x => x.CustomerPhone).HasMaxLength(30);
        b.Property(x => x.DiscountAmount).HasPrecision(18, 2);
        b.Property(x => x.DiscountReason).HasMaxLength(200);
        b.Property(x => x.CouponCode).HasMaxLength(30);
        b.Property(x => x.CouponDiscount).HasPrecision(18, 2);
        b.Property(x => x.Notes).HasMaxLength(1000);
        b.Property(x => x.CancelReason).HasMaxLength(300);
        b.OwnsOne(x => x.Delivery, d =>
        {
            d.Property(p => p.ZipCode).HasMaxLength(9).HasColumnName("delivery_zip_code");
            d.Property(p => p.Street).HasMaxLength(160).HasColumnName("delivery_street");
            d.Property(p => p.Number).HasMaxLength(20).HasColumnName("delivery_number");
            d.Property(p => p.Complement).HasMaxLength(80).HasColumnName("delivery_complement");
            d.Property(p => p.District).HasMaxLength(80).HasColumnName("delivery_district");
            d.Property(p => p.City).HasMaxLength(80).HasColumnName("delivery_city");
            d.Property(p => p.State).HasMaxLength(2).HasColumnName("delivery_state");
            d.Property(p => p.Reference).HasMaxLength(160).HasColumnName("delivery_reference");
        });
        b.Property<List<OrderFee>>("_fees").HasColumnName("fees").HasJsonConversion();
        b.Property<List<OrderPayment>>("_payments").HasColumnName("payments").HasJsonConversion();
        b.Property<List<StatusChange>>("_history").HasColumnName("history").HasJsonConversion();
        b.Ignore(x => x.Fees);
        b.Ignore(x => x.Payments);
        b.Ignore(x => x.History);
        b.Ignore(x => x.Subtotal);
        b.Ignore(x => x.PromotionDiscounts);
        b.Ignore(x => x.FeesTotal);
        b.Ignore(x => x.Total);
        b.Ignore(x => x.Paid);
        b.Ignore(x => x.Balance);
        b.Ignore(x => x.IsEditable);

        b.HasMany(x => x.Lines).WithOne().HasForeignKey("OrderId").OnDelete(DeleteBehavior.Cascade);
        b.Navigation(x => x.Lines).HasField("_lines").AutoInclude();

        // RN-SAL-05: número único por unidade.
        b.HasIndex(x => new { x.TenantId, x.EstablishmentId, x.Number }).IsUnique().HasFilter("number IS NOT NULL").AreNullsDistinct(false);
        b.HasIndex(x => new { x.TenantId, x.Status, x.CreatedOn });
        b.HasIndex(x => new { x.TenantId, x.CustomerId });
    }
}

internal sealed class OrderLineConfiguration : IEntityTypeConfiguration<OrderLine>
{
    public void Configure(EntityTypeBuilder<OrderLine> b)
    {
        b.ToTable("order_lines");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(200);
        b.Property(x => x.Sku).HasMaxLength(60);
        b.Property(x => x.Unit).HasMaxLength(6);
        b.Property(x => x.Ncm).HasMaxLength(8);
        b.Property(x => x.Notes).HasMaxLength(300);
        b.Property(x => x.Quantity).HasPrecision(18, 3);
        b.Property(x => x.UnitPrice).HasPrecision(18, 4);
        b.Property(x => x.PromotionDiscount).HasPrecision(18, 2);
        b.Property(x => x.AllocatedDiscount).HasPrecision(18, 2);
        b.Property<List<OrderKitComponent>>("_kitComponents").HasColumnName("kit_components").HasJsonConversion();
        b.Ignore(x => x.KitComponents);
        b.Property<List<OrderLineModifier>>("_modifiers").HasColumnName("modifiers").HasJsonConversion();
        b.Ignore(x => x.Modifiers);
        b.Ignore(x => x.Gross);
        b.Ignore(x => x.Total);
        b.HasIndex(x => x.ItemId);
    }
}

internal sealed class OrderSequenceConfiguration : IEntityTypeConfiguration<OrderSequence>
{
    public void Configure(EntityTypeBuilder<OrderSequence> b)
    {
        b.ToTable("order_sequences");
        b.HasKey(x => x.Id);
        b.HasIndex(x => new { x.TenantId, x.EstablishmentKey }).IsUnique();
    }
}

/// <summary>Usado só pelas ferramentas do EF (dotnet ef migrations).</summary>
internal sealed class SalesDbContextFactory : IDesignTimeDbContextFactory<SalesDbContext>
{
    public SalesDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<SalesDbContext>()
            .UseNpgsql("Host=localhost;Database=orbe", o => o.MigrationsHistoryTable("__ef_migrations_history", SalesModuleInfo.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;
        return new SalesDbContext(options, new ServiceCollection().AddOrbeInfrastructure().BuildServiceProvider());
    }
}

internal sealed class OrderRepository(SalesDbContext db, Orbe.Application.Abstractions.ITenantContext tenant) : IOrderRepository
{
    public Task<Order?> GetAsync(Guid id, CancellationToken cancellationToken) => db.Orders.SingleOrDefaultAsync(o => o.Id == id, cancellationToken);

    public async Task<PagedResult<Order>> SearchAsync(OrderSearchFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        var query = db.Orders.AsNoTracking().AsQueryable();
        if (filter.Status is { } status)
        {
            query = query.Where(o => o.Status == status);
        }
        else
        {
            query = query.Where(o => o.Status != OrderStatus.Draft || o.Lines.Any());
        }

        if (filter.Channel is { } channel)
        {
            query = query.Where(o => o.Channel == channel);
        }

        if (filter.PaymentStatus is { } payment)
        {
            query = query.Where(o => o.PaymentStatus == payment);
        }

        if (filter.CustomerId is { } customer)
        {
            query = query.Where(o => o.CustomerId == customer);
        }

        if (filter.From is { } from)
        {
            query = query.Where(o => o.CreatedOn >= from);
        }

        if (filter.To is { } to)
        {
            query = query.Where(o => o.CreatedOn < to);
        }

        if (!string.IsNullOrWhiteSpace(filter.Text))
        {
            var text = filter.Text.Trim().TrimStart('#');
            if (long.TryParse(text, out var number))
            {
                query = query.Where(o => o.Number == number);
            }
            else
            {
                var like = $"%{text}%";
                query = query.Where(o => EF.Functions.ILike(o.CustomerName!, like) || EF.Functions.ILike(o.CustomerPhone!, like));
            }
        }

        var items = await query.OrderByDescending(o => o.CreatedOn).Skip(page.Skip).Take(page.SafePageSize).ToListAsync(cancellationToken);
        var total = page.Skip == 0 && items.Count < page.SafePageSize ? items.Count : await query.LongCountAsync(cancellationToken);
        return new PagedResult<Order>(items, page.SafePage, page.SafePageSize, total);
    }

    public void Add(Order order) => db.Orders.Add(order);

    public async Task<long> NextNumberAsync(Guid? establishmentId, CancellationToken cancellationToken)
    {
        var key = establishmentId ?? Guid.Empty;
        var tenantId = tenant.RequireTenantId();

        // O contador da unidade é criado uma única vez, mesmo com dois caixas abrindo o primeiro pedido ao mesmo tempo.
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"INSERT INTO sales.order_sequences (id, tenant_id, establishment_key, last_number, created_at) VALUES ({Guid.CreateVersion7()}, {tenantId}, {key}, 0, now()) ON CONFLICT (tenant_id, establishment_key) DO NOTHING",
            cancellationToken);

        // SELECT ... FOR UPDATE trava o contador até o commit: dois caixas nunca recebem o mesmo número,
        // e um pedido que falha devolve o número (rollback) — sem buracos (RN-SAL-05).
        var sequence = await db.Sequences
            .FromSqlInterpolated($"SELECT s.*, s.xmin FROM sales.order_sequences s WHERE s.establishment_key = {key} FOR UPDATE")
            .SingleAsync(cancellationToken);
        return sequence.Next();
    }

    public async Task<Result<T>> InTransactionAsync<T>(Func<Task<Result<T>>> work, CancellationToken cancellationToken)
    {
        if (db.Database.CurrentTransaction is not null)
        {
            return await work();
        }

        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted, cancellationToken);
        var result = await work();
        if (result.IsSuccess)
        {
            await transaction.CommitAsync(cancellationToken);
        }
        else
        {
            await transaction.RollbackAsync(cancellationToken);
        }

        return result;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}

/// <summary>Somas para o painel. Totais calculados no banco a partir das linhas, taxas e descontos (sem carregar pedidos).</summary>
internal sealed class SalesSummaryReader(SalesDbContext db) : ISalesSummaryReader
{
    public async Task<(decimal Total, int Count)> SalesBetweenAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        var orders = await db.Orders.AsNoTracking()
            .Where(o => o.Status != OrderStatus.Draft && o.Status != OrderStatus.Canceled && o.PlacedAt >= from && o.PlacedAt < to)
            .ToListAsync(cancellationToken);
        return (orders.Sum(o => o.Total), orders.Count);
    }

    public async Task<(int OpenOrders, decimal ToReceive)> OpenAsync(CancellationToken cancellationToken)
    {
        var open = await db.Orders.AsNoTracking()
            .Where(o => o.Status != OrderStatus.Draft && o.Status != OrderStatus.Canceled && (o.Status != OrderStatus.Completed || o.PaymentStatus != PaymentStatus.Paid))
            .ToListAsync(cancellationToken);
        return (open.Count(o => o.Status != OrderStatus.Completed && o.Status != OrderStatus.Delivered), open.Sum(o => o.Balance));
    }
}

public sealed partial class SalesModule : IModule, IModuleMigrator
{
    public string Code => SalesModuleInfo.Code;

    public bool IsCore => true;

    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<SalesDbContext>(SalesModuleInfo.Schema, sp => sp.GetRequiredService<IOptions<DatabaseOptions>>().Value.ConnectionString);
        services.AddScoped<IOrderRepository, OrderRepository>();
        services.AddScoped<OrderStock>();
        services.AddScoped<IQuoteRepository, QuoteRepository>();
        services.AddScoped<ICouponRepository, CouponRepository>();
        services.AddScoped<CouponService>();
        services.AddScoped<IReturnRepository, ReturnRepository>();
        services.AddScoped<IStoreCreditRepository, StoreCreditRepository>();
        services.AddScoped<ISalesSummaryReader, SalesSummaryReader>();
        services.AddScoped<IOrderPayments, OrderPaymentsService>();
        services.AddScoped<ISalesStorefrontService, SalesStorefrontService>();
        services.AddScoped<ISalesFiscalQueries, SalesFiscalQueries>();
        services.AddScoped<ISalesPosService, SalesPosService>();
        services.AddScoped<OrderLinePricer>();
        services.AddScoped<ISalesTableService, SalesTableService>();
        services.AddScoped<ISalesCrmReader, SalesCrmReader>();
        services.AddScoped<ISalesCrmService, SalesCrmService>();
        services.AddSingleton<IQuoteDocument, QuoteDocument>();
        services.AddSingleton<IOrderReceiptDocument, OrderReceiptDocument>();
        services.AddHandlersFromAssembly(typeof(IOrderRepository).Assembly);

        if (configuration.GetValue("Outbox:Enabled", true))
        {
            services.AddSingleton<IHostedService, OutboxProcessor<SalesDbContext>>();
        }
    }

    public async Task MigrateAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        await services.GetRequiredService<SalesDbContext>().Database.MigrateAsync(cancellationToken);

    public void MapEndpoints(IEndpointRouteBuilder api)
    {
        MapQuoteEndpoints(api);
        MapCouponEndpoints(api);
        MapReturnEndpoints(api);
        var g = api.MapGroup("/sales/orders").WithTags("Sales");

        g.MapGet("/", async ([AsParameters] SearchOrdersRequest q, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new SearchOrdersQuery(q.Q, q.Status, q.Channel, q.PaymentStatus, q.CustomerId, q.From, q.To, q.Page ?? 1, q.PageSize ?? 25), ct)).ToHttp())
            .RequirePermission(SalesPermissions.OrdersRead)
            .Produces<PagedResult<OrderSummaryDto>>()
            .WithName("SearchOrders");

        api.MapGet("/sales/summary", async (IDispatcher d, CancellationToken ct) => (await d.Send(new GetSalesSummaryQuery(), ct)).ToHttp())
            .WithTags("Sales")
            .RequirePermission(SalesPermissions.OrdersRead)
            .Produces<SalesSummaryDto>()
            .WithName("GetSalesSummary");

        g.MapGet("/{id:guid}", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new GetOrderQuery(id), ct)).ToHttp())
            .RequirePermission(SalesPermissions.OrdersRead)
            .Produces<OrderDto>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithName("GetOrder");

        g.MapPost("/", async (SaveOrderCommand body, IDispatcher d, CancellationToken ct) =>
                (await d.Send(body with { Id = null }, ct)).ToCreated(o => $"/api/v1/sales/orders/{o.Id}"))
            .RequirePermission(SalesPermissions.OrdersWrite)
            .Produces<OrderDto>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .WithName("CreateOrder");

        g.MapPut("/{id:guid}", async (Guid id, SaveOrderCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body with { Id = id }, ct)).ToHttp())
            .RequirePermission(SalesPermissions.OrdersWrite)
            .Produces<OrderDto>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithName("UpdateOrder");

        g.MapPost("/{id:guid}/place", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new PlaceOrderCommand(id), ct)).ToHttp())
            .RequirePermission(SalesPermissions.OrdersWrite)
            .Produces<OrderDto>()
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithName("PlaceOrder");

        g.MapPost("/{id:guid}/status", async (Guid id, ChangeStatusRequest body, IDispatcher d, CancellationToken ct) => (await d.Send(new ChangeOrderStatusCommand(id, body.Status, body.Note), ct)).ToHttp())
            .RequirePermission(SalesPermissions.OrdersWrite)
            .Produces<OrderDto>()
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithName("ChangeOrderStatus");

        g.MapPost("/{id:guid}/cancel", async (Guid id, CancelRequest body, IDispatcher d, CancellationToken ct) => (await d.Send(new CancelOrderCommand(id, body.Reason), ct)).ToHttp())
            .RequirePermission(SalesPermissions.OrdersWrite)
            .Produces<OrderDto>()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .WithName("CancelOrder");

        g.MapPost("/{id:guid}/payments", async (Guid id, PaymentRequest body, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new AddOrderPaymentCommand(id, body.Method, body.Amount, body.Received, body.Reference), ct)).ToHttp())
            .RequirePermission(SalesPermissions.OrdersWrite)
            .Produces<OrderDto>()
            .ProducesValidationProblem()
            .WithName("AddOrderPayment");

        g.MapGet("/{id:guid}/receipt", async (Guid id, string? format, IDispatcher d, CancellationToken ct) =>
            {
                var result = await d.Send(new OrderReceiptPdfQuery(id, format ?? "thermal"), ct);
                return result.IsSuccess ? Results.File(result.Value.Content, "application/pdf", result.Value.FileName) : result.ToHttp();
            })
            .RequirePermission(SalesPermissions.OrdersRead)
            .Produces<Stream>(StatusCodes.Status200OK, "application/pdf")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithName("GetOrderReceipt");

        g.MapPost("/{id:guid}/send-whatsapp", async (Guid id, SendOrderWhatsAppApiRequest? body, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new SendOrderReceiptWhatsAppCommand(id, body?.Phone), ct)).ToHttp())
            .RequirePermission(SalesPermissions.OrdersWrite)
            .Produces<SendOrderWhatsAppResult>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithName("SendOrderReceiptWhatsApp");
    }
}

public sealed record SendOrderWhatsAppApiRequest(string? Phone = null);

public sealed record SearchOrdersRequest(
    [property: Microsoft.AspNetCore.Mvc.FromQuery(Name = "q")] string? Q,
    [property: Microsoft.AspNetCore.Mvc.FromQuery(Name = "status")] string? Status,
    [property: Microsoft.AspNetCore.Mvc.FromQuery(Name = "channel")] string? Channel,
    [property: Microsoft.AspNetCore.Mvc.FromQuery(Name = "paymentStatus")] string? PaymentStatus,
    [property: Microsoft.AspNetCore.Mvc.FromQuery(Name = "customerId")] Guid? CustomerId,
    [property: Microsoft.AspNetCore.Mvc.FromQuery(Name = "from")] DateTimeOffset? From,
    [property: Microsoft.AspNetCore.Mvc.FromQuery(Name = "to")] DateTimeOffset? To,
    [property: Microsoft.AspNetCore.Mvc.FromQuery(Name = "page")] int? Page,
    [property: Microsoft.AspNetCore.Mvc.FromQuery(Name = "pageSize")] int? PageSize);

public sealed record ChangeStatusRequest(string Status, string? Note);

public sealed record CancelRequest(string Reason);

public sealed record PaymentRequest(string Method, decimal Amount, decimal? Received, string? Reference);
