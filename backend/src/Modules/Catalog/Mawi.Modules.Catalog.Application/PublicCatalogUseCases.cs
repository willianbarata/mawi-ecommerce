using Mawi.Application.Abstractions;
using Mawi.Application.Messaging;
using Mawi.Application.Pagination;
using Mawi.Modules.Catalog.Contracts;
using Mawi.Modules.Catalog.Domain;
using Mawi.Modules.Inventory.Contracts;
using Mawi.SharedKernel.Results;
using Mawi.SharedKernel.Time;

namespace Mawi.Modules.Catalog.Application;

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

/// <summary>Foto de produto pela vitrine: redireciona para o link assinado do momento (404 se não for foto de produto desta loja).</summary>
public sealed record PublicImageQuery(Guid FileId, string Variant) : IQuery<Uri>;

internal sealed class PublicImageHandler(ITenantContext tenant, ItemImageResolver images) : IQueryHandler<PublicImageQuery, Uri>
{
    private static readonly HashSet<string> Variants = ["thumb", "medium", "large"];

    public async Task<Result<Uri>> Handle(PublicImageQuery r, CancellationToken cancellationToken)
    {
        if (!tenant.HasTenant)
        {
            return PublicCatalogErrors.StoreNotFound;
        }

        var url = Variants.Contains(r.Variant) ? await images.SignedPublicUrlAsync(r.FileId, r.Variant, cancellationToken) : null;
        return url is null ? PublicCatalogErrors.ImageNotFound : url;
    }
}

public static class PublicCatalogErrors
{
    public static readonly Error ImageNotFound = Error.NotFound("catalog.image_not_found", "Imagem não encontrada.");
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

        // Numeração infantil dupla: "19/20", "21/22" (e avulsos no meio, como "23").
        var ranges = list.Select(v => (Value: v, Match: System.Text.RegularExpressions.Regex.Match(v.Trim(), @"^(\d{1,4})(?:\s*[/-]\s*(\d{1,4}))?$"))).ToList();
        if (ranges.All(r => r.Match.Success))
        {
            static int Number(System.Text.RegularExpressions.Group g) => g.Success ? int.Parse(g.Value, System.Globalization.CultureInfo.InvariantCulture) : 0;
            return ranges.OrderBy(r => Number(r.Match.Groups[1])).ThenBy(r => Number(r.Match.Groups[2])).Select(r => r.Value).ToList();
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

/// <summary>
/// Filtros da vitrine (F4-FE-02): preço final (com promoção), só disponíveis, opções de variação
/// ("Cor:Azul"; mesma chave = OU, chaves diferentes = E) e ordenação.
/// </summary>
public sealed record PublicProductFilters(decimal? MinPrice = null, decimal? MaxPrice = null, bool InStock = false, IReadOnlyList<string>? Attributes = null, string? Sort = null)
{
    public bool Any => MinPrice is not null || MaxPrice is not null || InStock || Attributes is { Count: > 0 } || !string.IsNullOrWhiteSpace(Sort);

    /// <summary>Opções escolhidas agrupadas pela chave: { Cor: [Azul, Preto], Tamanho: [M] }.</summary>
    public IReadOnlyDictionary<string, HashSet<string>> AttributeGroups =>
        (Attributes ?? []).Select(a => a.Split(':', 2)).Where(p => p.Length == 2 && p[0].Trim().Length > 0 && p[1].Trim().Length > 0)
            .GroupBy(p => p[0].Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Select(p => p[1].Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase);
}

public sealed record PublicProductsQuery(string? Q, Guid? CategoryId, int Page = 1, int PageSize = 24, string Channel = SalesChannels.Ecommerce, PublicProductFilters? Filters = null)
    : IQuery<PagedResult<PublicProductCardDto>>;

public sealed record PublicFacetValueDto(string Value, int Count);

public sealed record PublicFacetDto(string Key, IReadOnlyList<PublicFacetValueDto> Values);

/// <summary>Faixa de preço, disponíveis e opções de variação dos produtos da busca/categoria, para montar os filtros.</summary>
public sealed record PublicFacetsDto(int Total, int Available, decimal MinPrice, decimal MaxPrice, IReadOnlyList<PublicFacetDto> Attributes);

public sealed record PublicFacetsQuery(string? Q, Guid? CategoryId, string Channel = SalesChannels.Ecommerce) : IQuery<PublicFacetsDto>;

/// <summary>Monta os cartões públicos (preço final, disponibilidade e capa) de uma lista de itens.</summary>
internal sealed class PublicCards(ItemImageResolver images, PublicPricing pricing)
{
    public async Task<List<(CatalogItem Item, PublicProductCardDto Card)>> BuildAsync(IReadOnlyList<CatalogItem> items, string channel, CancellationToken cancellationToken)
    {
        var keys = items.Select(i => (i.Id, (Guid?)null)).ToList();
        var prices = await pricing.PriceAsync(keys, channel, cancellationToken);
        var stockKeys = items.Where(i => i.TrackStock).SelectMany(i => i.Variants.Count > 0 ? i.Variants.Where(v => v.IsActive).Select(v => (i.Id, (Guid?)v.Id)) : [(i.Id, (Guid?)null)]).ToList();
        var stock = await pricing.AvailableAsync(stockKeys, cancellationToken);
        var cover = await images.ResolvePublicAsync(items.Select(i => i.Images.FirstOrDefault()).Where(x => x is not null).Select(x => x!), cancellationToken);

        return items.Select(i =>
        {
            var (price, before) = PublicPricing.Display(i.Price, i.CompareAtPrice, prices.TryGetValue((i.Id, null), out var q) ? q : null);
            var image = i.Images.FirstOrDefault() is { } refId && cover.TryGetValue(refId, out var img) ? img : null;
            var available = !i.TrackStock || stockKeys.Where(k => k.Item1 == i.Id).Any(k => stock.GetValueOrDefault(k) > 0);
            return (i, new PublicProductCardDto(i.Id, i.Slug, i.Name, i.ShortDescription, i.Unit, price, before, q.Promotion, image?.Thumb, image?.Medium, i.Variants.Any(v => v.IsActive), available, i.Tags));
        }).ToList();
    }

    /// <summary>Até 200 itens da busca/categoria (lojas dos pilotos ficam bem abaixo disso): filtros e facetas em memória.</summary>
    public static async Task<List<CatalogItem>> CandidatesAsync(ICatalogRepository repository, string? q, Guid? categoryId, string channel, CancellationToken cancellationToken)
    {
        var page = await repository.SearchAsync(new ItemSearchFilter(q, categoryId, null, ItemStatus.Active, channel, null, null, null), new PageRequest(1, PageRequest.MaxPageSize), cancellationToken);
        return page.Items.Where(i => i.Type != ItemType.Ingredient).ToList();
    }

    public static bool MatchesAttributes(CatalogItem item, IReadOnlyDictionary<string, HashSet<string>> groups) =>
        groups.Count == 0 || item.Variants.Where(v => v.IsActive).Any(v => groups.All(g => v.Attributes.Any(a => string.Equals(a.Key, g.Key, StringComparison.OrdinalIgnoreCase) && g.Value.Contains(a.Value))));
}

internal sealed class PublicProductsHandler(ITenantContext tenant, ICatalogRepository repository, PublicCards cards)
    : IQueryHandler<PublicProductsQuery, PagedResult<PublicProductCardDto>>
{
    public async Task<Result<PagedResult<PublicProductCardDto>>> Handle(PublicProductsQuery r, CancellationToken cancellationToken)
    {
        if (!tenant.HasTenant)
        {
            return PublicCatalogErrors.StoreNotFound;
        }

        var pageSize = Math.Clamp(r.PageSize, 1, 60);
        var pageNumber = Math.Max(1, r.Page);
        if (r.Filters is not { Any: true } f)
        {
            var page = await repository.SearchAsync(new ItemSearchFilter(r.Q, r.CategoryId, null, ItemStatus.Active, r.Channel, null, null, null), new PageRequest(pageNumber, pageSize), cancellationToken);
            var built = await cards.BuildAsync(page.Items.Where(i => i.Type != ItemType.Ingredient).ToList(), r.Channel, cancellationToken);
            return new PagedResult<PublicProductCardDto>(built.Select(x => x.Card).ToList(), page.Page, page.PageSize, page.TotalCount);
        }

        var groups = f.AttributeGroups;
        var candidates = (await PublicCards.CandidatesAsync(repository, r.Q, r.CategoryId, r.Channel, cancellationToken)).Where(i => PublicCards.MatchesAttributes(i, groups)).ToList();
        var all = (await cards.BuildAsync(candidates, r.Channel, cancellationToken)).Select(x => x.Card)
            .Where(c => (f.MinPrice is not { } min || c.Price >= min) && (f.MaxPrice is not { } max || c.Price <= max) && (!f.InStock || c.Available));
        all = f.Sort switch
        {
            "price_asc" => all.OrderBy(c => c.Price).ThenBy(c => c.Name),
            "price_desc" => all.OrderByDescending(c => c.Price).ThenBy(c => c.Name),
            "name" => all.OrderBy(c => c.Name, StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("pt-BR"), true)),
            "discount" => all.OrderByDescending(c => c.CompareAtPrice is { } before && before > 0 ? (before - c.Price) / before : 0).ThenBy(c => c.Name),
            _ => all,
        };
        var list = all.ToList();
        return new PagedResult<PublicProductCardDto>(list.Skip((pageNumber - 1) * pageSize).Take(pageSize).ToList(), pageNumber, pageSize, list.Count);
    }
}

internal sealed class PublicFacetsHandler(ITenantContext tenant, ICatalogRepository repository, PublicCards cards) : IQueryHandler<PublicFacetsQuery, PublicFacetsDto>
{
    public async Task<Result<PublicFacetsDto>> Handle(PublicFacetsQuery r, CancellationToken cancellationToken)
    {
        if (!tenant.HasTenant)
        {
            return PublicCatalogErrors.StoreNotFound;
        }

        var built = await cards.BuildAsync(await PublicCards.CandidatesAsync(repository, r.Q, r.CategoryId, r.Channel, cancellationToken), r.Channel, cancellationToken);
        if (built.Count == 0)
        {
            return new PublicFacetsDto(0, 0, 0, 0, []);
        }

        var attributes = built
            .SelectMany(x => x.Item.Variants.Where(v => v.IsActive).SelectMany(v => v.Attributes).Select(a => (x.Item.Id, a.Key, a.Value)).Distinct())
            .GroupBy(a => a.Key)
            .Select(g => new PublicFacetDto(g.Key, SizeOrder.Sort(g.Select(a => a.Value).Distinct())
                .Select(v => new PublicFacetValueDto(v, g.Where(a => a.Value == v).Select(a => a.Id).Distinct().Count())).ToList()))
            .OrderBy(f => f.Key)
            .ToList();
        return new PublicFacetsDto(built.Count, built.Count(x => x.Card.Available), built.Min(x => x.Card.Price), built.Max(x => x.Card.Price), attributes);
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
        var gallery = await images.ResolvePublicAsync(item.Images, cancellationToken);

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
        // Fotos pelo endereço estável da loja: o cardápio fica em cache (servidor e vitrine) e o link assinado expiraria.
        var cover = await images.ResolvePublicAsync(items.Select(i => i.Images.FirstOrDefault()).OfType<string>(), cancellationToken);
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
