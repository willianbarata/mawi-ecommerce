using Mawi.SharedKernel.Events;

namespace Mawi.Modules.Inventory.Contracts;

public static class InventoryModuleInfo
{
    public const string Code = "inventory";
    public const string Schema = "inventory";
}

public static class InventoryPermissions
{
    public const string StockRead = "inventory.stock.read";
    public const string StockWrite = "inventory.stock.write";
    public const string LocationsManage = "inventory.locations.manage";
    public const string PurchasesWrite = "inventory.purchases.write";
    public const string SuppliersWrite = "inventory.suppliers.write";
    public const string CountsWrite = "inventory.counts.write";
    public const string CountsApprove = "inventory.counts.approve";
}

/// <summary>Tipos de documento de origem que outros módulos usam ao movimentar estoque.</summary>
public static class StockDocumentTypes
{
    public const string Sale = "sale";
    public const string SaleReturn = "sale_return";
    public const string ServiceOrder = "service_order";
    public const string PurchaseEntry = "purchase_entry";
    public const string InventoryCount = "inventory_count";
    public const string Transfer = "transfer";

    /// <summary>RN-INV-05: baixa de insumos pela ficha técnica do prato vendido.</summary>
    public const string RecipeConsumption = "recipe_consumption";
}

public sealed record StockLevel(Guid ItemId, Guid? VariantId, Guid LocationId, decimal OnHand, decimal Reserved, decimal Available);

/// <summary>Baixa/estorno vindos de outros módulos (venda, devolução, OS). Quantidade sempre positiva.</summary>
public sealed record StockRequestLine(Guid ItemId, Guid? VariantId, decimal Quantity, string? LotNumber = null, IReadOnlyList<string>? Serials = null);

/// <summary>Saldo inicial vindo da importação do catálogo (RN-INV-08). Quantidade sempre positiva.</summary>
public sealed record InitialBalanceLine(Guid ItemId, Guid? VariantId, decimal Quantity, decimal? UnitCost = null);

/// <summary>API síncrona do estoque para vendas, PDV, e-commerce e OS.</summary>
public interface IInventoryService
{
    Task<IReadOnlyList<StockLevel>> GetLevelsAsync(IEnumerable<(Guid ItemId, Guid? VariantId)> items, Guid? locationId, CancellationToken cancellationToken);

    /// <summary>Baixa (venda, consumo de OS). Lotes saem por FEFO quando não informados (RN-INV-06).</summary>
    Task<SharedKernel.Results.Result> IssueAsync(Guid? locationId, IReadOnlyList<StockRequestLine> lines, string documentType, Guid documentId, CancellationToken cancellationToken);

    /// <summary>Estorno (devolução, cancelamento de venda).</summary>
    Task<SharedKernel.Results.Result> ReturnAsync(Guid? locationId, IReadOnlyList<StockRequestLine> lines, string documentType, Guid documentId, CancellationToken cancellationToken);

    /// <summary>RN-INV-03: reserva para pedido online; libera no cancelamento/expiração.</summary>
    Task<SharedKernel.Results.Result> ReserveAsync(Guid? locationId, IReadOnlyList<StockRequestLine> lines, CancellationToken cancellationToken);

    /// <summary>Itens e variações que já tiveram algum movimento, em qualquer local.</summary>
    Task<IReadOnlySet<(Guid ItemId, Guid? VariantId)>> WithMovementsAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken);

    /// <summary>
    /// RN-INV-08: lança o saldo inicial no local padrão, só para quem nunca teve movimento (os demais são ignorados).
    /// Grava tudo ou nada e devolve as peças lançadas.
    /// </summary>
    Task<SharedKernel.Results.Result<decimal>> SetInitialBalancesAsync(IReadOnlyList<InitialBalanceLine> lines, CancellationToken cancellationToken);

    Task ReleaseAsync(Guid? locationId, IReadOnlyList<StockRequestLine> lines, CancellationToken cancellationToken);
}

public sealed record StockLevelChangedIntegrationEvent(Guid TenantId, Guid ItemId, Guid? VariantId, Guid LocationId, decimal OnHand, decimal Available) : IntegrationEvent(TenantId);

public sealed record StockBelowMinimumIntegrationEvent(Guid TenantId, Guid ItemId, Guid? VariantId, Guid LocationId, decimal OnHand, decimal Minimum) : IntegrationEvent(TenantId);

public sealed record PurchaseEntryPostedIntegrationEvent(Guid TenantId, Guid EntryId, Guid? SupplierId, decimal Total, int? PaymentTermDays, string? InvoiceNumber) : IntegrationEvent(TenantId);
