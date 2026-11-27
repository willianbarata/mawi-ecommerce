using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Orbe.Application.Messaging;
using Orbe.Modules.Sales.Application;
using Orbe.Modules.Sales.Contracts;
using Orbe.Modules.Sales.Domain;
using Orbe.Web.Auth;
using Orbe.Web.Http;

namespace Orbe.Modules.Sales.Infrastructure;

internal sealed class CouponConfiguration : IEntityTypeConfiguration<Coupon>
{
    public void Configure(EntityTypeBuilder<Coupon> b)
    {
        b.ToTable("coupons");
        b.HasKey(x => x.Id);
        b.Property(x => x.Code).HasMaxLength(30);
        b.Property(x => x.Description).HasMaxLength(200);
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Value).HasPrecision(18, 2);
        b.Property(x => x.MinimumOrder).HasPrecision(18, 2);
        b.Property(x => x.MaxDiscount).HasPrecision(18, 2);
        b.PrimitiveCollection<List<string>>("_channels").HasColumnName("channels");
        b.Ignore(x => x.Channels);
        b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
    }
}

internal sealed class CouponRepository(SalesDbContext db) : ICouponRepository
{
    public async Task<IReadOnlyList<Coupon>> ListAsync(CancellationToken cancellationToken) => await db.Coupons.ToListAsync(cancellationToken);

    public Task<Coupon?> GetAsync(Guid id, CancellationToken cancellationToken) => db.Coupons.SingleOrDefaultAsync(c => c.Id == id, cancellationToken);

    public Task<Coupon?> GetByCodeAsync(string code, CancellationToken cancellationToken) => db.Coupons.SingleOrDefaultAsync(c => c.Code == code, cancellationToken);

    public Task<Coupon?> GetByCodeForUpdateAsync(string code, CancellationToken cancellationToken) =>
        db.Coupons.FromSqlInterpolated($"SELECT c.*, c.xmin FROM sales.coupons c WHERE c.code = {code} FOR UPDATE").SingleOrDefaultAsync(cancellationToken);

    public void Add(Coupon coupon) => db.Coupons.Add(coupon);

    public async Task<(int Orders, int CouponUses)> CustomerHistoryAsync(Guid customerId, string code, Guid? exceptOrderId, CancellationToken cancellationToken)
    {
        var orders = db.Orders.AsNoTracking().Where(o => o.CustomerId == customerId && o.Status != OrderStatus.Draft && o.Status != OrderStatus.Canceled && o.Id != exceptOrderId);
        return (await orders.CountAsync(cancellationToken), await orders.CountAsync(o => o.CouponCode == code, cancellationToken));
    }
}

public sealed partial class SalesModule
{
    internal static void MapCouponEndpoints(IEndpointRouteBuilder api)
    {
        var g = api.MapGroup("/sales/coupons").WithTags("Sales");

        g.MapGet("/", async (IDispatcher d, CancellationToken ct) => (await d.Send(new ListCouponsQuery(), ct)).ToHttp())
            .RequirePermission(SalesPermissions.OrdersRead)
            .Produces<IReadOnlyList<CouponDto>>()
            .WithName("ListCoupons");

        g.MapPost("/", async (SaveCouponCommand body, IDispatcher d, CancellationToken ct) =>
                (await d.Send(body with { Id = null }, ct)).ToCreated(c => $"/api/v1/sales/coupons/{c.Id}"))
            .RequirePermission(SalesPermissions.OrdersSupervise)
            .Produces<CouponDto>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithName("CreateCoupon");

        g.MapPut("/{id:guid}", async (Guid id, SaveCouponCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body with { Id = id }, ct)).ToHttp())
            .RequirePermission(SalesPermissions.OrdersSupervise)
            .Produces<CouponDto>()
            .ProducesValidationProblem()
            .WithName("UpdateCoupon");

        g.MapPost("/validate", async (ValidateCouponCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body, ct)).ToHttp())
            .RequirePermission(SalesPermissions.OrdersWrite)
            .Produces<CouponApplication>()
            .ProducesValidationProblem()
            .WithName("ValidateCoupon");
    }
}
