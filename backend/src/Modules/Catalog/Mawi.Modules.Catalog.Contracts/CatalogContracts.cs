using Mawi.SharedKernel.Events;

namespace Mawi.Modules.Catalog.Contracts;

public static class CatalogModuleInfo
{
    public const string Code = "catalog";
    public const string Schema = "catalog";
}

public static class CatalogPermissions
{
    public const string ItemsRead = "catalog.items.read";
    public const string ItemsWrite = "catalog.items.write";
    public const string PricesWrite = "catalog.prices.write";
}

/// <summary>Canais em que um item pode aparecer (docs/20 §20.4).</summary>
public static class SalesChannels
{
    public const string Pos = "pos";
    public const string Ecommerce = "ecommerce";
    public const string Menu = "menu";
    public const string Scheduling = "scheduling";
    public const string ServiceOrders = "serviceorders";

    public static readonly string[] All = [Pos, Ecommerce, Menu, Scheduling, ServiceOrders];
}

public sealed record KitComponentSnapshot(Guid ItemId, decimal Quantity);

/// <summary>Visão do item para outros módulos (vendas, estoque, PDV) — preço e dados congelados no pedido.</summary>
public sealed record CatalogItemSnapshot(
    Guid ItemId,
    Guid? VariantId,
    string Name,
    string? Sku,
    string Type,
    string Unit,
    bool Fractional,
    decimal Price,
    string? Ncm,
    bool TrackStock,
    IReadOnlyList<KitComponentSnapshot>? KitComponents = null);

/// <summary>Custo e unidade do item (ficha técnica / CMV — F8-BE-08).</summary>
public sealed record ItemCostSnapshot(Guid ItemId, string Name, string Type, string Unit, decimal? CostPrice, decimal Price, bool TrackStock);

/// <summary>API síncrona do catálogo para outros módulos.</summary>
public interface ICatalogQueries
{
    /// <summary>Custo de compra, unidade e preço dos itens (insumos e pratos) para a ficha técnica.</summary>
    Task<IReadOnlyList<ItemCostSnapshot>> GetCostsAsync(IEnumerable<Guid> itemIds, CancellationToken cancellationToken);

    Task<IReadOnlyList<CatalogItemSnapshot>> GetForSaleAsync(IEnumerable<(Guid ItemId, Guid? VariantId)> items, CancellationToken cancellationToken);

    /// <summary>
    /// CA-FOOD-01/02: valida os complementos escolhidos para o item (grupos do próprio item, mín/máx, repetição,
    /// disponibilidade, grupos obrigatórios) e calcula o acréscimo por unidade com os preços atuais do catálogo.
    /// </summary>
    Task<Mawi.SharedKernel.Results.Result<PricedModifiers>> PriceModifiersAsync(Guid itemId, IReadOnlyList<ModifierChoice> choices, CancellationToken cancellationToken);

    /// <summary>F5-BE-03: igual ao anterior, com o preço e o limite de escolhas da variação (tamanho da pizza).</summary>
    Task<Mawi.SharedKernel.Results.Result<PricedModifiers>> PriceModifiersAsync(Guid itemId, Guid? variantId, IReadOnlyList<ModifierChoice> choices, CancellationToken cancellationToken);
}

/// <summary>Complemento escolhido pelo comprador: só referências e quantidade — preço sempre do catálogo.</summary>
public sealed record ModifierChoice(Guid GroupId, Guid OptionId, int Quantity);

public sealed record PricedModifierChoice(Guid GroupId, string GroupName, Guid OptionId, string OptionName, int Quantity);

/// <summary>Acréscimo por unidade do item e as escolhas com nomes congelados.</summary>
public sealed record PricedModifiers(decimal Extra, IReadOnlyList<PricedModifierChoice> Choices)
{
    public static readonly PricedModifiers None = new(0m, []);

    /// <summary>"Massa: Tradicional · Borda: Catupiry · Adicionais: 2x Bacon".</summary>
    public string Describe() => string.Join(" · ", Choices.GroupBy(c => c.GroupName).Select(g =>
        $"{g.Key}: {string.Join(", ", g.Select(c => c.Quantity > 1 ? $"{c.Quantity}x {c.OptionName}" : c.OptionName))}"));
}

public sealed record CatalogItemCreatedIntegrationEvent(Guid TenantId, Guid ItemId, string Name, string Type) : IntegrationEvent(TenantId);

public sealed record CatalogItemUpdatedIntegrationEvent(Guid TenantId, Guid ItemId, string Name, string Status) : IntegrationEvent(TenantId);

public sealed record CatalogItemPriceChangedIntegrationEvent(Guid TenantId, Guid ItemId, Guid? VariantId, decimal OldPrice, decimal NewPrice) : IntegrationEvent(TenantId);

public static class PricingPermissions
{
    public const string Read = "catalog.prices.read";
    public const string Write = CatalogPermissions.PricesWrite;
}

public sealed record PriceRequestLine(Guid ItemId, Guid? VariantId, decimal Quantity);

/// <summary>Pedido de cotação: quem compra, por qual canal, em qual unidade e quando (padrão: agora).</summary>
public sealed record PriceRequest(IReadOnlyList<PriceRequestLine> Lines, string? Channel = null, Guid? EstablishmentId = null, Guid? CustomerId = null, IReadOnlyList<string>? CustomerTags = null, DateTimeOffset? At = null);

public sealed record PricedLineResult(Guid ItemId, Guid? VariantId, string Name, decimal Quantity, decimal BasePrice, decimal UnitPrice, Guid? PriceListId, decimal Discount, Guid? PromotionId, string? PromotionName, decimal Total);

public sealed record PriceQuote(IReadOnlyList<PricedLineResult> Lines, decimal Subtotal, decimal Discount, decimal Total, bool FreeShipping, IReadOnlyList<Guid> AppliedPromotions);

/// <summary>Motor de preço efetivo (RN-CAT-02) para vendas, PDV, loja e cardápio. Itens desconhecidos ficam de fora.</summary>
public interface IPricingService
{
    Task<PriceQuote> QuoteAsync(PriceRequest request, CancellationToken cancellationToken);
}

// ---------- Cardápio digital (F5-BE-02): catálogo do canal "menu" numa chamada ----------

public sealed record MenuCategorySnapshot(Guid Id, string Name, string Slug, int Order);

public sealed record MenuVariantPrice(Guid VariantId, decimal Price);

public sealed record MenuVariantLimit(Guid VariantId, int Max);

public sealed record MenuModifierOption(Guid Id, string Name, decimal Price, bool Available, IReadOnlyList<MenuVariantPrice>? VariantPrices);

public sealed record MenuModifierGroup(Guid Id, string Name, int Min, int Max, bool AllowRepeat, string Pricing, string Kind, IReadOnlyList<MenuModifierOption> Options, IReadOnlyList<MenuVariantLimit>? VariantLimits);

public sealed record MenuVariant(Guid Id, string Label, decimal Price, bool Available);

public sealed record MenuItemSnapshot(
    Guid Id,
    string Slug,
    string Name,
    string? Description,
    Guid? CategoryId,
    decimal Price,
    decimal? CompareAtPrice,
    string? PromotionName,
    Uri? Thumb,
    Uri? Medium,
    bool Available,
    IReadOnlyList<string> Tags,
    IReadOnlyList<MenuVariant> Variants,
    IReadOnlyList<MenuModifierGroup> ModifierGroups);

public sealed record CatalogMenu(IReadOnlyList<MenuCategorySnapshot> Categories, IReadOnlyList<MenuItemSnapshot> Items);

/// <summary>Itens ativos do canal com preço efetivo, disponibilidade, tamanhos e complementos (sem custo nem dados fiscais).</summary>
public interface ICatalogMenu
{
    Task<CatalogMenu> GetMenuAsync(string channel, CancellationToken cancellationToken);

    /// <summary>F7-BE-03: itens do PDV (canal "pos") com códigos de barras, SKU, unidade e preço do canal, para o cache offline.</summary>
    Task<IReadOnlyList<PosCatalogItem>> GetPosCatalogAsync(CancellationToken cancellationToken);
}

public sealed record PosCatalogVariant(Guid Id, string Label, string? Sku, string? Barcode, decimal Price);

public sealed record PosCatalogItem(Guid Id, string Name, string? Sku, IReadOnlyList<string> Barcodes, string Unit, bool Fractional, string Type, decimal Price, bool TrackStock, IReadOnlyList<PosCatalogVariant> Variants);

// ---------- Lista de produtos para Google e Meta (F4-BE-09) ----------

/// <summary>Uma oferta: o produto ou, quando há grade, cada variação (<see cref="ItemId"/> agrupa). Foto relativa = na própria loja.</summary>
public sealed record FeedProduct(Guid Id, Guid ItemId, string Slug, string Name, string Description, decimal Price, decimal? CompareAtPrice, bool Available, IReadOnlyList<Uri> Images, string? Brand, string? Category, string? Barcode, IReadOnlyDictionary<string, string> Attributes);

public interface IProductFeed
{
    /// <summary>Produtos à venda na loja virtual, com foto e preço; <c>null</c> quando o domínio não é de nenhuma loja.</summary>
    Task<IReadOnlyList<FeedProduct>?> ListAsync(CancellationToken cancellationToken);
}
