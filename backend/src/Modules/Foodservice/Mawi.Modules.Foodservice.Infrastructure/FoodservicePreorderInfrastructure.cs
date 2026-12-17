using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Mawi.Application.Messaging;
using Mawi.Infrastructure.Persistence;
using Mawi.Modules.Foodservice.Application;
using Mawi.Modules.Foodservice.Contracts;
using Mawi.Modules.Foodservice.Domain;
using Mawi.Web.Auth;
using Mawi.Web.Http;

namespace Mawi.Modules.Foodservice.Infrastructure;

internal sealed class PreorderProductConfiguration : IEntityTypeConfiguration<PreorderProduct>
{
    public void Configure(EntityTypeBuilder<PreorderProduct> b)
    {
        b.ToTable("preorder_products");
        b.HasKey(x => x.Id);
        b.Property(x => x.DepositPercent).HasPrecision(5, 2);
        b.HasIndex(x => new { x.TenantId, x.ItemId }).IsUnique();
    }
}

internal sealed class PreorderConfiguration : IEntityTypeConfiguration<Preorder>
{
    public void Configure(EntityTypeBuilder<Preorder> b)
    {
        b.ToTable("preorders");
        b.HasKey(x => x.Id);
        b.Property(x => x.Token).HasMaxLength(32);
        b.Property(x => x.CustomerName).HasMaxLength(120);
        b.Property(x => x.CustomerPhone).HasMaxLength(20);
        b.Property(x => x.Notes).HasMaxLength(500);
        b.Property(x => x.Source).HasMaxLength(20);
        b.Property(x => x.Total).HasPrecision(18, 2);
        b.Property(x => x.Deposit).HasPrecision(18, 2);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Ignore(x => x.Lines);
        b.Ignore(x => x.Payments);
        b.Ignore(x => x.Paid);
        b.Ignore(x => x.Balance);
        b.Property<List<PreorderLine>>("_lines").HasColumnName("lines").HasJsonConversion();
        b.Property<List<PreorderPayment>>("_payments").HasColumnName("payments").HasJsonConversion();
        b.HasIndex(x => new { x.TenantId, x.Token }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.ReadyDate });
    }
}

internal sealed class PreorderRepository(FoodserviceDbContext db) : IPreorderRepository
{
    public async Task<IReadOnlyList<PreorderProduct>> ListProductsAsync(CancellationToken cancellationToken) => await db.PreorderProducts.ToListAsync(cancellationToken);

    public Task<PreorderProduct?> GetProductAsync(Guid id, CancellationToken cancellationToken) => db.PreorderProducts.SingleOrDefaultAsync(x => x.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Preorder>> ListAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        await db.Preorders.Where(x => x.ReadyDate >= from && x.ReadyDate <= to).Take(1000).ToListAsync(cancellationToken);

    public Task<Preorder?> GetAsync(Guid id, CancellationToken cancellationToken) => db.Preorders.SingleOrDefaultAsync(x => x.Id == id, cancellationToken);

    public Task<Preorder?> GetByTokenAsync(string token, CancellationToken cancellationToken) => db.Preorders.SingleOrDefaultAsync(x => x.Token == token, cancellationToken);

    public void Add<T>(T entity)
        where T : class => db.Add(entity);

    public void Remove<T>(T entity)
        where T : class => db.Remove(entity);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}

public sealed record PreorderPaymentRequest(string Method, decimal Amount);

public sealed record PreorderStatusRequest(string Status);

/// <summary>Rotas de encomendas (F8-BE-07).</summary>
internal static class PreorderEndpoints
{
    public static void Map(IEndpointRouteBuilder api)
    {
        var fs = api.MapGroup("/foodservice").WithTags("Foodservice - Preorders");
        fs.MapGet("/preorder-products", async (IDispatcher d, CancellationToken ct) => (await d.Send(new ListPreorderProductsQuery(), ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.MenuManage).Produces<IReadOnlyList<PreorderProductDto>>().WithName("ListPreorderProducts");
        fs.MapPost("/preorder-products", async (SavePreorderProductCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body with { Id = null }, ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.MenuManage).Produces<PreorderProductDto>().ProducesValidationProblem().WithName("CreatePreorderProduct");
        fs.MapPut("/preorder-products/{id:guid}", async (Guid id, SavePreorderProductCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body with { Id = id }, ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.MenuManage).Produces<PreorderProductDto>().ProducesValidationProblem().WithName("UpdatePreorderProduct");
        fs.MapDelete("/preorder-products/{id:guid}", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new DeletePreorderProductCommand(id), ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.MenuManage).Produces(StatusCodes.Status204NoContent).WithName("DeletePreorderProduct");

        fs.MapGet("/preorders", async (DateOnly? from, DateOnly? to, IDispatcher d, CancellationToken ct) => (await d.Send(new ListPreordersQuery(from, to), ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.OrdersRead).Produces<IReadOnlyList<PreorderDto>>().WithName("ListPreorders");
        fs.MapPost("/preorders", async (CreatePreorderCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body with { Source = "panel" }, ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.OrdersManage).Produces<PreorderDto>().ProducesValidationProblem().WithName("CreatePreorder");
        fs.MapPost("/preorders/{id:guid}/payments", async (Guid id, PreorderPaymentRequest body, IDispatcher d, CancellationToken ct) => (await d.Send(new AddPreorderPaymentCommand(id, body.Method, body.Amount), ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.OrdersManage).Produces<PreorderDto>().ProducesValidationProblem().WithName("AddPreorderPayment");
        fs.MapPost("/preorders/{id:guid}/status", async (Guid id, PreorderStatusRequest body, IDispatcher d, CancellationToken ct) => (await d.Send(new AdvancePreorderCommand(id, body.Status), ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.OrdersManage).Produces<PreorderDto>().WithName("AdvancePreorder");
        fs.MapGet("/production-plan", async (DateOnly date, IDispatcher d, CancellationToken ct) => (await d.Send(new ProductionPlanQuery(date), ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.OrdersRead).Produces<ProductionPlanDto>().WithName("GetProductionPlan");

        var pub = api.MapGroup("/public/menu/preorders").WithTags("Foodservice - Public").AllowAnonymous();
        pub.MapGet("/options", async (IDispatcher d, CancellationToken ct) => (await d.Send(new GetPreorderOptionsQuery(), ct)).ToHttp())
            .Produces<IReadOnlyList<PublicPreorderProductDto>>().WithName("GetPublicPreorderOptions");
        api.MapPost("/public/menu/preorders", async (PlacePublicPreorderCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body, ct)).ToHttp())
            .WithTags("Foodservice - Public").AllowAnonymous().Produces<PublicPreorderDto>().ProducesValidationProblem().WithName("PlacePublicPreorder");
        pub.MapGet("/{token}", async (string token, IDispatcher d, CancellationToken ct) => (await d.Send(new GetPublicPreorderQuery(token), ct)).ToHttp())
            .Produces<PublicPreorderDto>().ProducesProblem(StatusCodes.Status404NotFound).WithName("GetPublicPreorder");
    }
}
