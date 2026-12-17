using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Mawi.Application.Abstractions;
using Mawi.Application.Messaging;
using Mawi.Application.Pagination;
using Mawi.Infrastructure.Persistence;
using Mawi.Modules.Sales.Application;
using Mawi.Modules.Sales.Contracts;
using Mawi.Modules.Sales.Domain;
using Mawi.Web.Auth;
using Mawi.Web.Http;

namespace Mawi.Modules.Sales.Infrastructure;

internal sealed class ReturnConfiguration : IEntityTypeConfiguration<Return>
{
    public void Configure(EntityTypeBuilder<Return> b)
    {
        b.ToTable("returns");
        b.HasKey(x => x.Id);
        b.Property(x => x.CustomerName).HasMaxLength(160);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.RefundMethod).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Reason).HasMaxLength(500);
        b.Ignore(x => x.Total);

        b.HasMany(x => x.Lines).WithOne().HasForeignKey("ReturnId").OnDelete(DeleteBehavior.Cascade);
        b.Navigation(x => x.Lines).HasField("_lines").AutoInclude();

        b.HasIndex(x => new { x.TenantId, x.Number }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.OrderId });
        b.HasIndex(x => new { x.TenantId, x.CustomerId });
    }
}

internal sealed class ReturnLineConfiguration : IEntityTypeConfiguration<ReturnLine>
{
    public void Configure(EntityTypeBuilder<ReturnLine> b)
    {
        b.ToTable("return_lines");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(200);
        b.Property(x => x.Sku).HasMaxLength(60);
        b.Property(x => x.Quantity).HasPrecision(18, 3);
        b.Property(x => x.UnitPrice).HasPrecision(18, 4);
        b.Property(x => x.Destination).HasConversion<string>().HasMaxLength(20);
        b.Property<List<OrderKitComponent>>("_kitComponents").HasColumnName("kit_components").HasJsonConversion();
        b.Ignore(x => x.KitComponents);
        b.Ignore(x => x.Total);
    }
}

internal sealed class CustomerStoreCreditConfiguration : IEntityTypeConfiguration<CustomerStoreCredit>
{
    public void Configure(EntityTypeBuilder<CustomerStoreCredit> b)
    {
        b.ToTable("store_credits");
        b.HasKey(x => x.Id);
        b.Property(x => x.Balance).HasPrecision(18, 2);
        b.Property<List<StoreCreditTransaction>>("_transactions").HasColumnName("transactions").HasJsonConversion();
        b.Ignore(x => x.Transactions);

        b.HasIndex(x => new { x.TenantId, x.CustomerId }).IsUnique();
    }
}

internal sealed class ReturnRepository(SalesDbContext db, ITenantContext tenant) : IReturnRepository
{
    public async Task<Return?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        await db.Returns.SingleOrDefaultAsync(r => r.Id == id, cancellationToken);

    public async Task<PagedResult<Return>> SearchAsync(Guid? orderId, Guid? customerId, PageRequest page, CancellationToken cancellationToken)
    {
        var q = db.Returns.AsQueryable();
        if (orderId is { } oid)
        {
            q = q.Where(r => r.OrderId == oid);
        }

        if (customerId is { } cid)
        {
            q = q.Where(r => r.CustomerId == cid);
        }

        var total = await q.CountAsync(cancellationToken);
        var items = await q.OrderByDescending(r => r.CreatedOn)
            .Skip((page.Page - 1) * page.PageSize)
            .Take(page.PageSize)
            .ToListAsync(cancellationToken);

        return new PagedResult<Return>(items, page.Page, page.PageSize, total);
    }

    public void Add(Return ret) => db.Returns.Add(ret);

    public async Task<long> NextNumberAsync(CancellationToken cancellationToken)
    {
        var tenantId = tenant.RequireTenantId();
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"INSERT INTO sales.order_sequences (id, tenant_id, establishment_key, last_number, created_at) VALUES ({Guid.CreateVersion7()}, {tenantId}, {Return.SequenceKey}, 0, now()) ON CONFLICT (tenant_id, establishment_key) DO NOTHING",
            cancellationToken);

        var sequence = await db.Sequences
            .FromSqlInterpolated($"SELECT s.*, s.xmin FROM sales.order_sequences s WHERE s.establishment_key = {Return.SequenceKey} FOR UPDATE")
            .SingleAsync(cancellationToken);

        var number = sequence.Next();
        await db.SaveChangesAsync(cancellationToken);
        return number;
    }

    public Task<List<Return>> ListByOrderAsync(Guid orderId, CancellationToken cancellationToken) =>
        db.Returns.Where(r => r.OrderId == orderId && r.Status != ReturnStatus.Canceled).ToListAsync(cancellationToken);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}

internal sealed class StoreCreditRepository(SalesDbContext db) : IStoreCreditRepository
{
    public Task<CustomerStoreCredit?> GetByCustomerIdAsync(Guid customerId, CancellationToken cancellationToken) =>
        db.StoreCredits.SingleOrDefaultAsync(c => c.CustomerId == customerId, cancellationToken);

    public Task<CustomerStoreCredit?> GetByCustomerIdForUpdateAsync(Guid customerId, CancellationToken cancellationToken) =>
        db.StoreCredits
            .FromSqlInterpolated($"SELECT s.*, s.xmin FROM sales.store_credits s WHERE s.customer_id = {customerId} FOR UPDATE")
            .SingleOrDefaultAsync(cancellationToken);

    public void Add(CustomerStoreCredit credit) => db.StoreCredits.Add(credit);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}

public sealed record CreateReturnApiRequest(
    string Reason,
    string RefundMethod,
    IReadOnlyList<CreateReturnLineRequest> Lines);

public sealed record CreateExchangeApiRequest(
    string Reason,
    IReadOnlyList<CreateReturnLineRequest> ReturnedLines,
    IReadOnlyList<OrderLineRequest> NewLines,
    string? RefundMethod = null);

public sealed partial class SalesModule
{
    internal static void MapReturnEndpoints(IEndpointRouteBuilder api)
    {
        var g = api.MapGroup("/sales").WithTags("Sales");

        g.MapPost("/orders/{id:guid}/returns", async (Guid id, CreateReturnApiRequest req, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new CreateReturnCommand(id, req.Reason, req.RefundMethod, req.Lines), ct)).ToHttp())
            .RequirePermission(SalesPermissions.OrdersWrite)
            .Produces<ReturnDto>()
            .WithName("CreateOrderReturn");

        g.MapPost("/orders/{id:guid}/exchanges", async (Guid id, CreateExchangeApiRequest req, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new CreateExchangeCommand(id, req.Reason, req.ReturnedLines, req.NewLines, req.RefundMethod), ct)).ToHttp())
            .RequirePermission(SalesPermissions.OrdersWrite)
            .Produces<ExchangeResultDto>()
            .WithName("CreateOrderExchange");

        g.MapGet("/returns", async (Guid? orderId, Guid? customerId, int? page, int? pageSize, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new SearchReturnsQuery(orderId, customerId, page ?? 1, pageSize ?? 25), ct)).ToHttp())
            .RequirePermission(SalesPermissions.OrdersRead)
            .Produces<PagedResult<ReturnSummaryDto>>()
            .WithName("SearchReturns");

        g.MapGet("/returns/{id:guid}", async (Guid id, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new GetReturnQuery(id), ct)).ToHttp())
            .RequirePermission(SalesPermissions.OrdersRead)
            .Produces<ReturnDto>()
            .WithName("GetReturn");

        g.MapGet("/customers/{customerId:guid}/store-credit", async (Guid customerId, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new GetCustomerStoreCreditQuery(customerId), ct)).ToHttp())
            .RequirePermission(SalesPermissions.OrdersRead)
            .Produces<CustomerStoreCreditDto>()
            .WithName("GetCustomerStoreCredit");
    }
}
