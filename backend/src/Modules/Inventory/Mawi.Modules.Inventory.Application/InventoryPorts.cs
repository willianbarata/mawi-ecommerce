using Mawi.Application.Pagination;
using Mawi.Modules.Inventory.Domain;

namespace Mawi.Modules.Inventory.Application;

/// <summary>Persistência do módulo (um contexto, uma unidade de trabalho).</summary>
public interface IInventoryRepository
{
    // Locais
    Task<StockLocation?> GetLocationAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<StockLocation>> ListLocationsAsync(bool includeInactive, CancellationToken cancellationToken);

    void Add(StockLocation location);

    // Saldos e movimentos
    Task<StockItem?> GetStockAsync(Guid itemId, Guid? variantId, Guid locationId, CancellationToken cancellationToken);

    Task<IReadOnlyList<StockItem>> ListStockAsync(IReadOnlyCollection<Guid> itemIds, Guid? locationId, CancellationToken cancellationToken);

    Task<IReadOnlyList<StockItem>> ListStockAtLocationAsync(Guid locationId, CancellationToken cancellationToken);

    Task<PagedResult<StockItem>> SearchStockAsync(Guid? itemId, Guid? locationId, bool belowMinimum, PageRequest page, CancellationToken cancellationToken);

    /// <summary>Saldos rastreados para edição, de vários itens de uma vez.</summary>
    Task<IReadOnlyList<StockItem>> LoadStockAsync(IReadOnlyCollection<Guid> itemIds, Guid locationId, CancellationToken cancellationToken);

    Task<IReadOnlySet<(Guid ItemId, Guid? VariantId)>> WithMovementsAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken);

    void Add(StockItem stock);

    void Add(StockMovement movement);

    Task<PagedResult<StockMovement>> KardexAsync(Guid itemId, Guid? variantId, Guid? locationId, PageRequest page, CancellationToken cancellationToken);

    // Lotes e séries
    Task<IReadOnlyList<Lot>> ListLotsAsync(Guid itemId, Guid? variantId, Guid? locationId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Lot>> ExpiringLotsAsync(DateOnly until, CancellationToken cancellationToken);

    void Add(Lot lot);

    Task<IReadOnlyList<SerialNumber>> FindSerialsAsync(IReadOnlyCollection<string> serials, CancellationToken cancellationToken);

    Task<IReadOnlyList<SerialNumber>> SearchSerialsAsync(string? text, Guid? itemId, CancellationToken cancellationToken);

    void Add(SerialNumber serial);

    // Fornecedores e entradas
    Task<Supplier?> GetSupplierAsync(Guid id, CancellationToken cancellationToken);

    Task<Supplier?> FindSupplierByDocumentAsync(string document, CancellationToken cancellationToken);

    Task<PagedResult<Supplier>> SearchSuppliersAsync(string? text, PageRequest page, CancellationToken cancellationToken);

    void Add(Supplier supplier);

    Task<IReadOnlyList<SupplierItemLink>> FindLinksAsync(Guid supplierId, IReadOnlyCollection<string> supplierCodes, CancellationToken cancellationToken);

    void Add(SupplierItemLink link);

    Task<PurchaseEntry?> GetEntryAsync(Guid id, CancellationToken cancellationToken);

    Task<bool> AccessKeyExistsAsync(string accessKey, CancellationToken cancellationToken);

    Task<PagedResult<PurchaseEntry>> ListEntriesAsync(string? status, PageRequest page, CancellationToken cancellationToken);

    void Add(PurchaseEntry entry);

    // Inventários
    Task<InventoryCount?> GetCountAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<InventoryCount>> ListCountsAsync(CancellationToken cancellationToken);

    void Add(InventoryCount count);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
