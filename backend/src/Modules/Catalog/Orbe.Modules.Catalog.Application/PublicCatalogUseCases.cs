using Orbe.Application.Abstractions;
using Orbe.Application.Messaging;
using Orbe.Application.Pagination;
using Orbe.Modules.Catalog.Contracts;
using Orbe.Modules.Catalog.Domain;
using Orbe.Modules.Inventory.Contracts;
using Orbe.SharedKernel.Results;
using Orbe.SharedKernel.Time;

namespace Orbe.Modules.Catalog.Application;

// ---------- Catálogo público da loja virtual (F4-BE-02 / F4-FE-02..03) ----------
// Lido sem login: o tenant vem do host (middleware). Só itens ativos, do canal pedido, sem custo nem dados fiscais.

public sealed record PublicCategoryDto(Guid Id, string Name, string Slug, Guid? ParentId, int Products);

public sealed record PublicProductCardDto(
    Guid Id,
    string Slug,
    string Name,
    string? ShortDescription,
    string Unit,
    decimal Price,
    decimal? CompareAtPrice,
    string? PromotionName,
    Uri? Thumb,
    Uri? Medium,
    bool HasVariants,
    bool Available,
    IReadOnlyList<string> Tags);

public sealed record PublicVariantDto(Guid Id, string Label, IReadOnlyDictionary<string, string> Attributes, decimal Price, bool Available);

public sealed record PublicModifierOptionDto(Guid Id, string Name, decimal Price, bool Available, IReadOnlyList<ModifierVariantPrice>? VariantPrices = null);

public sealed record PublicModifierGroupDto(Guid Id, string Name, int Min, int Max, bool AllowRepeat, string Pricing, IReadOnlyList<PublicModifierOptionDto> Options, string Kind = "Standard", IReadOnlyList<ModifierVariantLimit>? VariantLimits = null);

public sealed record PublicProductDto(
    Guid Id,
    string Slug,
    string Name,
    string? ShortDescription,
    string? Description,
    string Unit,
    bool Fractional,
    decimal Price,
    decimal? CompareAtPrice,
    string? PromotionName,
    bool Available,
    Guid? CategoryId,
    string? CategoryName,
    IReadOnlyList<ItemImageDto> Gallery,
    IReadOnlyDictionary<string, IReadOnlyList<string>> Options,
    IReadOnlyList<PublicVariantDto> Variants,
    IReadOnlyList<PublicModifierGroupDto> ModifierGroups,
    IReadOnlyList<string> Tags);

internal static class PublicModifiers
{
    public static PublicModifierGroupDto ToDto(ModifierGroup g) =>
        new(g.Id, g.Name, g.Min, g.Max, g.AllowRepeat, g.Pricing.ToString(), g.Options.Select(o => new PublicModifierOptionDto(o.Id, o.Name, o.Price, o.Available, o.VariantPrices)).ToList(), g.Kind.ToString(), g.VariantLimits.Count > 0 ? g.VariantLimits : null);
}

public static class PublicCatalogErrors
{
    public static readonly Error StoreNotFound = Error.NotFound("catalog.store_not_found", "Loja não encontrada.");
    public static readonly Error ProductNotFound = Error.NotFound("catalog.product_not_found", "Produto não encontrado.");
}

/// <summary>Preço efetivo (tabela + promoção do canal) e disponibilidade em estoque, para os cards e a página do produto.</summary>
internal sealed class PublicPricing(IPricingService pricing, IInventoryService inventory, IClock clock)
{
    public async Task<Dictionary<(Guid, Guid?), (decimal Price, decimal Discount, string? Promotion)>> PriceAsync(IEnumerable<(Guid ItemId, Guid? VariantId)> lines, string channel, CancellationToken ct)
    {
        var list = lines.Distinct().ToList();
        if (list.Count == 0)
        {
            return [];
        }

        // Cada linha é cotada sozinha (1 unidade): numa cotação única as promoções por quantidade
        // ("leve 3 pague 2") somariam as variações e produtos da vitrine como se fossem um carrinho.
        var result = new Dictionary<(Guid, Guid?), (decimal Price, decimal Discount, string? Promotion)>();
        var now = clock.UtcNow;
        foreach (var line in list)
        {
            var quote = await pricing.QuoteAsync(new PriceRequest([new PriceRequestLine(line.ItemId, line.VariantId, 1m)], channel, null, null, null, now), ct);
            if (quote.Lines.FirstOrDefault() is { } q)
            {
                result[line] = (q.UnitPrice, q.Discount, q.Discount > 0 ? q.PromotionName : null);
            }
        }

        return result;
    }

    /// <summary>Quantidade disponível somando os locais (reservas já descontadas).</summary>
    public async Task<Dictionary<(Guid, Guid?), decimal>> AvailableAsync(IEnumerable<(Guid ItemId, Guid? VariantId)> lines, CancellationToken ct)
    {
        var list = lines.Distinct().ToList();
        if (list.Count == 0)
        {
            return [];
        }

        var levels = await inventory.GetLevelsAsync(list, null, ct);
        return levels.GroupBy(l => (l.ItemId, l.VariantId)).ToDictionary(g => g.Key, g => g.Sum(x => x.Available));
    }

    public static (decimal Price, decimal? CompareAt) Display(decimal basePrice, decimal? compareAt, (decimal Price, decimal Discount, string? Promotion)? quoted)
    {
        var unit = quoted?.Price ?? basePrice;
        var final = unit - (quoted?.Discount ?? 0m);
        var before = quoted is { Discount: > 0 } ? unit : compareAt;
        return (final, before > final ? before : null);
    }
}

/// <summary>Ordem natural das opções da grade: tamanhos de roupa (PP → XGG), números (34, 36…) e o resto na ordem de cadastro.</summary>
public static class SizeOrder
{
    private static readonly string[] Apparel = ["RN", "PP", "P", "M", "G", "GG", "XG", "XGG", "EG", "EGG", "XS", "S", "L", "XL", "XXL"];

    public static IReadOnlyList<string> Sort(IEnumerable<string> values)
    {
        var list = values.ToList();
        if (list.All(v => Array.IndexOf(Apparel, v.Trim().ToUpperInvariant()) >= 0))
        {
            return list.OrderBy(v => Array.IndexOf(Apparel, v.Trim().ToUpperInvariant())).ToList();
        }

        if (list.All(v => decimal.TryParse(v, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out _)))
        {
            return list.OrderBy(v => decimal.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToList();
        }

        return list;
    }
}

public sealed record PublicCategoriesQuery(string Channel = SalesChannels.Ecommerce) : IQuery<IReadOnlyList<PublicCategoryDto>>;

internal sealed class PublicCategoriesHandler(ITenantContext tenant, ICatalogRepository repository) : IQueryHandler<PublicCategoriesQuery, IReadOnlyList<PublicCategoryDto>>
{
    public async Task<Result<IReadOnlyList<PublicCategoryDto>>> Handle(PublicCategoriesQuery r, CancellationToken cancellationToken)
    {
        if (!tenant.HasTenant)
        {
            return PublicCatalogErrors.StoreNotFound;
        }

        var categories = await repository.GetCategoriesAsync(cancellationToken);
        var items = await repository.SearchAsync(new ItemSearchFilter(null, null, null, ItemStatus.Active, r.Channel, null, null, null), new PageRequest(1, PageRequest.MaxPageSize), cancellationToken);
        var counts = items.Items.Where(i => i.Type != ItemType.Ingredient && i.CategoryId is not null).GroupBy(i => i.CategoryId!.Value).ToDictionary(g => g.Key, g => g.Count());
        IReadOnlyList<PublicCategoryDto> list = categories.Where(c => c.IsActive)
            .Select(c => new PublicCategoryDto(c.Id, c.Name, c.Slug, c.ParentId, counts.GetValueOrDefault(c.Id)))
            .Where(c => c.Products > 0)
            .OrderBy(c => categories.First(x => x.Id == c.Id).Order).ThenBy(c => c.Name)
            .ToList();
        return Result.Success(list);
    }
}

public sealed record PublicProductsQuery(string? Q, Guid? CategoryId, int Page = 1, int PageSize = 24, string Channel = SalesChannels.Ecommerce) : IQuery<PagedResult<PublicProductCardDto>>;

internal sealed class PublicProductsHandler(ITenantContext tenant, ICatalogRepository repository, ItemImageResolver images, PublicPricing pricing)
    : IQueryHandler<PublicProductsQuery, PagedResult<PublicProductCardDto>>
{
    public async Task<Result<PagedResult<PublicProductCardDto>>> Handle(PublicProductsQuery r, CancellationToken cancellationToken)
    {
        if (!tenant.HasTenant)
        {
            return PublicCatalogErrors.StoreNotFound;
        }

        var page = await repository.SearchAsync(new ItemSearchFilter(r.Q, r.CategoryId, null, ItemStatus.Active, r.Channel, null, null, null), new PageRequest(r.Page, Math.Min(r.PageSize, 60)), cancellationToken);
        var items = page.Items.Where(i => i.Type != ItemType.Ingredient).ToList();
        var keys = items.Select(i => (i.Id, (Guid?)null)).ToList();
        var prices = await pricing.PriceAsync(keys, r.Channel, cancellationToken);
        var stockKeys = items.Where(i => i.TrackStock).SelectMany(i => i.Variants.Count > 0 ? i.Variants.Where(v => v.IsActive).Select(v => (i.Id, (Guid?)v.Id)) : [(i.Id, (Guid?)null)]).ToList();
        var stock = await pricing.AvailableAsync(stockKeys, cancellationToken);
        var cover = await images.ResolveAsync(items.Select(i => i.Images.FirstOrDefault()).Where(x => x is not null).Select(x => x!), cancellationToken);

        var cards = items.Select(i =>
        {
            var (price, before) = PublicPricing.Display(i.Price, i.CompareAtPrice, prices.TryGetValue((i.Id, null), out var q) ? q : null);
            var image = i.Images.FirstOrDefault() is { } refId && cover.TryGetValue(refId, out var img) ? img : null;
            var available = !i.TrackStock || stockKeys.Where(k => k.Item1 == i.Id).Any(k => stock.GetValueOrDefault(k) > 0);
            return new PublicProductCardDto(i.Id, i.Slug, i.Name, i.ShortDescription, i.Unit, price, before, q.Promotion, image?.Thumb, image?.Medium, i.Variants.Any(v => v.IsActive), available, i.Tags);
        }).ToList();
        return new PagedResult<PublicProductCardDto>(cards, page.Page, page.PageSize, page.TotalCount);
    }
}

public sealed record PublicProductQuery(string SlugOrId, string Channel = SalesChannels.Ecommerce) : IQuery<PublicProductDto>;

internal sealed class PublicProductHandler(ITenantContext tenant, ICatalogRepository repository, ItemImageResolver images, PublicPricing pricing)
    : IQueryHandler<PublicProductQuery, PublicProductDto>
{
    public async Task<Result<PublicProductDto>> Handle(PublicProductQuery r, CancellationToken cancellationToken)
    {
        if (!tenant.HasTenant)
        {
            return PublicCatalogErrors.StoreNotFound;
        }

        var item = Guid.TryParse(r.SlugOrId, out var id) ? await repository.GetItemAsync(id, cancellationToken) : await repository.GetItemBySlugAsync(r.SlugOrId, cancellationToken);
        if (item is null || item.Status != ItemStatus.Active || item.Type == ItemType.Ingredient || !item.Channels.Contains(r.Channel))
        {
            return PublicCatalogErrors.ProductNotFound;
        }

        var variants = item.Variants.Where(v => v.IsActive).OrderBy(v => v.Id).ToList();
        var keys = new List<(Guid, Guid?)> { (item.Id, null) };
        keys.AddRange(variants.Select(v => (item.Id, (Guid?)v.Id)));
        var prices = await pricing.PriceAsync(keys, r.Channel, cancellationToken);
        var stock = item.TrackStock ? await pricing.AvailableAsync(variants.Count > 0 ? keys.Skip(1) : keys, cancellationToken) : [];
        var gallery = await images.ResolveAsync(item.Images, cancellationToken);

        var (price, before) = PublicPricing.Display(item.Price, item.CompareAtPrice, prices.TryGetValue((item.Id, null), out var q) ? q : null);
        var publicVariants = variants.Select(v =>
        {
            var (vp, _) = PublicPricing.Display(item.PriceOf(v.Id), null, prices.TryGetValue((item.Id, v.Id), out var vq) ? vq : null);
            return new PublicVariantDto(v.Id, v.Label, v.Attributes, vp, !item.TrackStock || stock.GetValueOrDefault((item.Id, v.Id)) > 0);
        }).ToList();
        var available = !item.TrackStock || (variants.Count > 0 ? publicVariants.Any(v => v.Available) : stock.GetValueOrDefault((item.Id, null)) > 0);

        // Opções da grade na ordem dos atributos (Tamanho: P, M, G · Cor: Azul, Preto).
        var options = variants.SelectMany(v => v.Attributes).GroupBy(a => a.Key)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<string>)SizeOrder.Sort(g.Select(a => a.Value).Distinct()));

        var groups = new List<PublicModifierGroupDto>();
        if (item.ModifierGroupIds.Count > 0)
        {
            var all = (await repository.GetModifierGroupsAsync(cancellationToken)).ToDictionary(g => g.Id);
            groups = item.ModifierGroupIds.Where(all.ContainsKey).Select(gid => all[gid])
                .Select(PublicModifiers.ToDto)
                .ToList();
        }

        var categoryName = item.CategoryId is { } cid ? (await repository.GetCategoryAsync(cid, cancellationToken))?.Name : null;
        return new PublicProductDto(
            item.Id, item.Slug, item.Name, item.ShortDescription, item.Description, item.Unit, item.Fractional, price, before, q.Promotion, available,
            item.CategoryId, categoryName, item.Images.Where(gallery.ContainsKey).Select(x => gallery[x]).ToList(), options, publicVariants, groups, item.Tags);
    }
}

/// <summary>F5-BE-02: cardápio completo do canal (categorias e itens com tamanhos e complementos) para o módulo de cardápio digital.</summary>
internal sealed class CatalogMenuService(ICatalogRepository repository, ItemImageResolver images, PublicPricing pricing) : ICatalogMenu
{
    public async Task<CatalogMenu> GetMenuAsync(string channel, CancellationToken cancellationToken)
    {
        var page = await repository.SearchAsync(new ItemSearchFilter(null, null, null, ItemStatus.Active, channel, null, null, null), new PageRequest(1, PageRequest.MaxPageSize), cancellationToken);
        var ids = page.Items.Where(i => i.Type != ItemType.Ingredient).Select(i => i.Id).ToList();
        var items = (await repository.GetItemsAsync(ids, cancellationToken)).Where(i => i.Status == ItemStatus.Active && i.Channels.Contains(channel)).ToList();

        var keys = items.SelectMany(i => new[] { (i.Id, (Guid?)null) }.Concat(i.Variants.Where(v => v.IsActive).Select(v => (i.Id, (Guid?)v.Id)))).ToList();
        var prices = await pricing.PriceAsync(keys, channel, cancellationToken);
        var stockKeys = items.Where(i => i.TrackStock).SelectMany(i => i.Variants.Any(v => v.IsActive) ? i.Variants.Where(v => v.IsActive).Select(v => (i.Id, (Guid?)v.Id)) : [(i.Id, (Guid?)null)]).ToList();
        var stock = await pricing.AvailableAsync(stockKeys, cancellationToken);
        var cover = await images.ResolveAsync(items.Select(i => i.Images.FirstOrDefault()).OfType<string>(), cancellationToken);
        var groups = (await repository.GetModifierGroupsAsync(cancellationToken)).ToDictionary(g => g.Id);

        var menuItems = items.Select(i =>
        {
            var (price, before) = PublicPricing.Display(i.Price, i.CompareAtPrice, prices.TryGetValue((i.Id, null), out var q) ? q : null);
            // Tamanhos do menor para o maior: preço do tamanho e, na pizza, o preço/limite de sabores do tamanho.
            var flavorGroup = i.ModifierGroupIds.Where(groups.ContainsKey).Select(gid => groups[gid]).FirstOrDefault(g => g.Kind == ModifierGroupKind.PizzaFlavors);
            var variants = i.Variants.Where(v => v.IsActive)
                .OrderBy(v => i.PriceOf(v.Id))
                .ThenBy(v => flavorGroup?.MaxFor(v.Id) ?? 0)
                .ThenBy(v => flavorGroup?.Options.Select(o => o.PriceFor(v.Id)).DefaultIfEmpty(0m).Min() ?? 0m)
                .Select(v =>
                {
                    var (vp, _) = PublicPricing.Display(i.PriceOf(v.Id), null, prices.TryGetValue((i.Id, v.Id), out var vq) ? vq : null);
                    return new MenuVariant(v.Id, v.Label, vp, !i.TrackStock || stock.GetValueOrDefault((i.Id, v.Id)) > 0);
                }).ToList();
            var available = !i.TrackStock || (variants.Count > 0 ? variants.Any(v => v.Available) : stock.GetValueOrDefault((i.Id, null)) > 0);
            var image = i.Images.FirstOrDefault() is { } refId && cover.TryGetValue(refId, out var img) ? img : null;
            var modifierGroups = i.ModifierGroupIds.Where(groups.ContainsKey).Select(gid => groups[gid]).Select(g => new MenuModifierGroup(
                g.Id, g.Name, g.Min, g.Max, g.AllowRepeat, g.Pricing.ToString(), g.Kind.ToString(),
                g.Options.Select(o => new MenuModifierOption(o.Id, o.Name, o.Price, o.Available, o.VariantPrices?.Select(p => new MenuVariantPrice(p.VariantId, p.Price)).ToList())).ToList(),
                g.VariantLimits.Count > 0 ? g.VariantLimits.Select(l => new MenuVariantLimit(l.VariantId, l.Max)).ToList() : null)).ToList();
            return new MenuItemSnapshot(i.Id, i.Slug, i.Name, i.ShortDescription ?? i.Description, i.CategoryId, price, before, q.Promotion, image?.Thumb, image?.Medium, available, i.Tags, variants, modifierGroups);
        }).OrderBy(i => i.Name).ToList();

        var used = menuItems.Where(i => i.CategoryId is not null).Select(i => i.CategoryId!.Value).ToHashSet();
        var categories = (await repository.GetCategoriesAsync(cancellationToken))
            .Where(c => c.IsActive && used.Contains(c.Id))
            .OrderBy(c => c.Order).ThenBy(c => c.Name)
            .Select(c => new MenuCategorySnapshot(c.Id, c.Name, c.Slug, c.Order))
            .ToList();
        return new CatalogMenu(categories, menuItems);
    }

    public async Task<IReadOnlyList<PosCatalogItem>> GetPosCatalogAsync(CancellationToken cancellationToken)
    {
        var page = await repository.SearchAsync(new ItemSearchFilter(null, null, null, ItemStatus.Active, SalesChannels.Pos, null, null, null), new PageRequest(1, PageRequest.MaxPageSize), cancellationToken);
        var items = (await repository.GetItemsAsync(page.Items.Where(i => i.Type != ItemType.Ingredient).Select(i => i.Id), cancellationToken))
            .Where(i => i.Status == ItemStatus.Active && i.Channels.Contains(SalesChannels.Pos)).ToList();
        var keys = items.SelectMany(i => new[] { (i.Id, (Guid?)null) }.Concat(i.Variants.Where(v => v.IsActive).Select(v => (i.Id, (Guid?)v.Id)))).ToList();
        var prices = await pricing.PriceAsync(keys, SalesChannels.Pos, cancellationToken);
        decimal Price(Guid item, Guid? variant, decimal fallback) => prices.TryGetValue((item, variant), out var q) ? q.Price - q.Discount : fallback;
        return items.OrderBy(i => i.Name).Select(i => new PosCatalogItem(
            i.Id, i.Name, i.Sku, i.Barcodes, i.Unit, i.Fractional, i.Type.ToString(), Price(i.Id, null, i.Price), i.TrackStock,
            i.Variants.Where(v => v.IsActive).Select(v => new PosCatalogVariant(v.Id, v.Label, v.Sku, v.Barcode, Price(i.Id, v.Id, i.PriceOf(v.Id)))).ToList())).ToList();
    }
}
