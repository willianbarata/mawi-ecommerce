using Mawi.Application.Abstractions;
using Mawi.Application.Pagination;
using Mawi.Modules.Catalog.Contracts;
using Mawi.Modules.Catalog.Domain;

namespace Mawi.Modules.Catalog.Application;

/// <summary>
/// F4-BE-09: produtos da loja para o Google Merchant Center e o catálogo da Meta, com o mesmo preço e a mesma disponibilidade da vitrine.
/// Sem foto ou sem preço o anúncio seria recusado, então o produto fica de fora.
/// </summary>
internal sealed class ProductFeed(ITenantContext tenant, ICatalogRepository repository, ItemImageResolver images, PublicPricing pricing) : IProductFeed
{
    private const string Channel = SalesChannels.Ecommerce;

    public async Task<IReadOnlyList<FeedProduct>?> ListAsync(CancellationToken cancellationToken)
    {
        if (!tenant.HasTenant)
        {
            return null;
        }

        var brands = (await repository.GetBrandsAsync(cancellationToken)).ToDictionary(b => b.Id, b => b.Name);
        var categories = (await repository.GetCategoriesAsync(cancellationToken)).ToDictionary(c => c.Id, c => c.Name);
        var result = new List<FeedProduct>();
        for (var number = 1; ; number++)
        {
            var page = await repository.SearchAsync(new ItemSearchFilter(null, null, null, ItemStatus.Active, Channel, null, null, null), new PageRequest(number, PageRequest.MaxPageSize), cancellationToken);
            var ids = page.Items.Where(i => i.Type is not ItemType.Ingredient && i.Images.Count > 0).Select(i => i.Id).ToList();
            result.AddRange(await BuildAsync(await repository.GetItemsAsync(ids, cancellationToken), brands, categories, cancellationToken));
            if (page.Items.Count == 0 || (long)number * PageRequest.MaxPageSize >= page.TotalCount)
            {
                return result;
            }
        }
    }

    private async Task<List<FeedProduct>> BuildAsync(IReadOnlyList<CatalogItem> items, Dictionary<Guid, string> brands, Dictionary<Guid, string> categories, CancellationToken cancellationToken)
    {
        var offers = items.SelectMany(i => i.Variants.Any(v => v.IsActive)
            ? i.Variants.Where(v => v.IsActive).Select(v => (Item: i, Variant: (Variant?)v))
            : [(Item: i, Variant: null)]).ToList();
        var prices = await pricing.PriceAsync(offers.Select(o => (o.Item.Id, o.Variant?.Id)), Channel, cancellationToken);
        var stock = await pricing.AvailableAsync(offers.Where(o => o.Item.TrackStock).Select(o => (o.Item.Id, o.Variant?.Id)), cancellationToken);
        var gallery = await images.ResolvePublicAsync(items.SelectMany(i => i.Images), cancellationToken);

        var result = new List<FeedProduct>();
        foreach (var (item, variant) in offers)
        {
            var key = (item.Id, variant?.Id);
            var basePrice = variant is null ? item.Price : item.PriceOf(variant.Id);
            var (price, before) = PublicPricing.Display(basePrice, item.CompareAtPrice, prices.TryGetValue(key, out var quoted) ? quoted : null);
            var photos = item.Images.Where(gallery.ContainsKey).Select(r => gallery[r].Large ?? gallery[r].Medium).OfType<Uri>().ToList();
            if (price <= 0 || photos.Count == 0)
            {
                continue;
            }

            result.Add(new FeedProduct(
                variant?.Id ?? item.Id,
                item.Id,
                item.Slug,
                item.Name,
                item.Description ?? item.ShortDescription ?? item.Name,
                price,
                before,
                !item.TrackStock || stock.GetValueOrDefault(key) > 0,
                photos,
                item.BrandId is { } b ? brands.GetValueOrDefault(b) : null,
                item.CategoryId is { } c ? categories.GetValueOrDefault(c) : null,
                variant is null ? item.Barcodes.FirstOrDefault() : variant.Barcode,
                variant?.Attributes ?? new Dictionary<string, string>()));
        }

        return result;
    }
}
