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
    bool TrackStock);

/// <summary>API síncrona do catálogo para outros módulos.</summary>
public interface ICatalogQueries
{
    Task<IReadOnlyList<CatalogItemSnapshot>> GetForSaleAsync(IEnumerable<(Guid ItemId, Guid? VariantId)> items, CancellationToken cancellationToken);
}

public sealed record CatalogItemCreatedIntegrationEvent(Guid TenantId, Guid ItemId, string Name, string Type) : IntegrationEvent(TenantId);

public sealed record CatalogItemPriceChangedIntegrationEvent(Guid TenantId, Guid ItemId, Guid? VariantId, decimal OldPrice, decimal NewPrice) : IntegrationEvent(TenantId);
