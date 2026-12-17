using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Mawi.Application.Messaging;
using Mawi.Infrastructure.Persistence;
using Mawi.Modules.Catalog.Application;
using Mawi.Modules.Catalog.Contracts;
using Mawi.Modules.Catalog.Domain;
using Mawi.Web.Auth;
using Mawi.Web.Http;

namespace Mawi.Modules.Catalog.Infrastructure;

internal sealed class PriceListConfiguration : IEntityTypeConfiguration<PriceList>
{
    public void Configure(EntityTypeBuilder<PriceList> b)
    {
        b.ToTable("price_lists");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(120);
        b.Property(x => x.CustomerTag).HasMaxLength(60);
        b.Property(x => x.Channel).HasMaxLength(30);
        b.Property<List<PriceListEntry>>("_entries").HasColumnName("entries").HasJsonConversion();
        b.Ignore(x => x.Entries);
        b.Ignore(x => x.Specificity);
    }
}

internal sealed class PromotionConfiguration : IEntityTypeConfiguration<Promotion>
{
    public void Configure(EntityTypeBuilder<Promotion> b)
    {
        b.ToTable("promotions");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(120);
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Value).HasPrecision(18, 2);
        b.PrimitiveCollection<List<Guid>>("_itemIds").HasColumnName("item_ids");
        b.PrimitiveCollection<List<Guid>>("_categoryIds").HasColumnName("category_ids");
        b.PrimitiveCollection<List<string>>("_channels").HasColumnName("channels");
        b.PrimitiveCollection<List<int>>("_daysOfWeek").HasColumnName("days_of_week");
        b.Ignore(x => x.ItemIds);
        b.Ignore(x => x.CategoryIds);
        b.Ignore(x => x.Channels);
        b.Ignore(x => x.DaysOfWeek);
    }
}

internal sealed class PricingRepository(CatalogDbContext db) : IPricingRepository
{
    public async Task<IReadOnlyList<PriceList>> ListPriceListsAsync(bool onlyActive, CancellationToken cancellationToken) =>
        await db.Set<PriceList>().Where(l => !onlyActive || l.IsActive).OrderBy(l => l.Name).ToListAsync(cancellationToken);

    public Task<PriceList?> GetPriceListAsync(Guid id, CancellationToken cancellationToken) => db.Set<PriceList>().SingleOrDefaultAsync(l => l.Id == id, cancellationToken);

    public void Add(PriceList list) => db.Set<PriceList>().Add(list);

    public async Task<IReadOnlyList<Promotion>> ListPromotionsAsync(bool onlyActive, CancellationToken cancellationToken) =>
        await db.Set<Promotion>().Where(p => !onlyActive || p.IsActive).OrderBy(p => p.Name).ToListAsync(cancellationToken);

    public Task<Promotion?> GetPromotionAsync(Guid id, CancellationToken cancellationToken) => db.Set<Promotion>().SingleOrDefaultAsync(p => p.Id == id, cancellationToken);

    public void Add(Promotion promotion) => db.Set<Promotion>().Add(promotion);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}

internal static class PricingEndpoints
{
    public static void Map(RouteGroupBuilder catalog)
    {
        catalog.MapGet("/price-lists", async (IDispatcher d, CancellationToken ct) => (await d.Send(new ListPriceListsQuery(), ct)).ToHttp())
            .RequirePermission(CatalogPermissions.ItemsRead)
            .Produces<IReadOnlyList<PriceListDto>>()
            .WithName("ListPriceLists");

        catalog.MapGet("/price-lists/{id:guid}", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new GetPriceListQuery(id), ct)).ToHttp())
            .RequirePermission(CatalogPermissions.ItemsRead)
            .Produces<PriceListDto>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithName("GetPriceList");

        catalog.MapPost("/price-lists", async (SavePriceListCommand body, IDispatcher d, CancellationToken ct) =>
                (await d.Send(body with { Id = null }, ct)).ToCreated(id => $"/api/v1/catalog/price-lists/{id}"))
            .RequirePermission(CatalogPermissions.PricesWrite)
            .Produces<Guid>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .WithName("CreatePriceList");

        catalog.MapPut("/price-lists/{id:guid}", async (Guid id, SavePriceListCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body with { Id = id }, ct)).ToHttp())
            .RequirePermission(CatalogPermissions.PricesWrite)
            .Produces<Guid>()
            .ProducesValidationProblem()
            .WithName("UpdatePriceList");

        catalog.MapGet("/promotions", async (IDispatcher d, CancellationToken ct) => (await d.Send(new ListPromotionsQuery(), ct)).ToHttp())
            .RequirePermission(CatalogPermissions.ItemsRead)
            .Produces<IReadOnlyList<PromotionDto>>()
            .WithName("ListPromotions");

        catalog.MapGet("/promotions/{id:guid}", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new GetPromotionQuery(id), ct)).ToHttp())
            .RequirePermission(CatalogPermissions.ItemsRead)
            .Produces<PromotionDto>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithName("GetPromotion");

        catalog.MapPost("/promotions", async (SavePromotionCommand body, IDispatcher d, CancellationToken ct) =>
                (await d.Send(body with { Id = null }, ct)).ToCreated(id => $"/api/v1/catalog/promotions/{id}"))
            .RequirePermission(CatalogPermissions.PricesWrite)
            .Produces<Guid>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .WithName("CreatePromotion");

        catalog.MapPut("/promotions/{id:guid}", async (Guid id, SavePromotionCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body with { Id = id }, ct)).ToHttp())
            .RequirePermission(CatalogPermissions.PricesWrite)
            .Produces<Guid>()
            .ProducesValidationProblem()
            .WithName("UpdatePromotion");

        catalog.MapPost("/pricing/quote", async (PriceRequest body, IDispatcher d, CancellationToken ct) => (await d.Send(new QuotePricesQuery(body), ct)).ToHttp())
            .RequirePermission(CatalogPermissions.ItemsRead)
            .Produces<PriceQuote>()
            .WithName("QuotePrices");
    }
}
