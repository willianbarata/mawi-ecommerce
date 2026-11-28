using Orbe.SharedKernel.Events;

namespace Orbe.Modules.Catalog.Contracts;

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

/// <summary>API síncrona do catálogo para outros módulos.</summary>
public interface ICatalogQueries
{
    Task<IReadOnlyList<CatalogItemSnapshot>> GetForSaleAsync(IEnumerable<(Guid ItemId, Guid? VariantId)> items, CancellationToken cancellationToken);

    /// <summary>
    /// CA-FOOD-01/02: valida os complementos escolhidos para o item (grupos do próprio item, mín/máx, repetição,
    /// disponibilidade, grupos obrigatórios) e calcula o acréscimo por unidade com os preços atuais do catálogo.
    /// </summary>
    Task<Orbe.SharedKernel.Results.Result<PricedModifiers>> PriceModifiersAsync(Guid itemId, IReadOnlyList<ModifierChoice> choices, CancellationToken cancellationToken);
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
