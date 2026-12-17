using Mawi.SharedKernel.Domain;
using Mawi.SharedKernel.Results;

namespace Mawi.Modules.Inventory.Domain;

public enum LocationKind
{
    Warehouse = 0,
    Store = 1,
    Vehicle = 2,
}

/// <summary>Tipo de movimento (docs/20 §20.5). O sinal da quantidade diz se entra ou sai.</summary>
public enum MovementKind
{
    PurchaseIn = 0,
    Sale = 1,
    Return = 2,
    Adjustment = 3,
    Loss = 4,
    TransferOut = 5,
    TransferIn = 6,
    ServiceOrderConsumption = 7,
    RecipeConsumption = 8,
    Count = 9,
    InitialBalance = 10,
}

/// <summary>Local de estoque: depósito, loja ou veículo do técnico (por unidade).</summary>
public sealed class StockLocation : AggregateRoot<Guid>
{
    private StockLocation()
    {
    }

    private StockLocation(Guid tenantId, string name, LocationKind kind, Guid? establishmentId)
        : base(Ids.New(), tenantId)
    {
        Name = name;
        Kind = kind;
        EstablishmentId = establishmentId;
        IsActive = true;
        AllowNegative = true;
    }

    public string Name { get; private set; } = string.Empty;

    public LocationKind Kind { get; private set; }

    public Guid? EstablishmentId { get; private set; }

    public bool IsDefault { get; private set; }

    public bool IsActive { get; private set; }

    /// <summary>RN-INV-04: permitir saldo negativo (padrão sim no PDV).</summary>
    public bool AllowNegative { get; private set; }

    public static Result<StockLocation> Create(Guid tenantId, string name, LocationKind kind, Guid? establishmentId)
    {
        name = name?.Trim() ?? string.Empty;
        if (name.Length is 0 or > 80)
        {
            return InventoryErrors.InvalidLocationName;
        }

        return new StockLocation(tenantId, name, kind, establishmentId);
    }

    public Result Update(string name, LocationKind kind, Guid? establishmentId, bool allowNegative, bool isActive)
    {
        name = name?.Trim() ?? string.Empty;
        if (name.Length is 0 or > 80)
        {
            return InventoryErrors.InvalidLocationName;
        }

        if (!isActive && IsDefault)
        {
            return InventoryErrors.DefaultLocationRequired;
        }

        Name = name;
        Kind = kind;
        EstablishmentId = establishmentId;
        AllowNegative = allowNegative;
        IsActive = isActive;
        return Result.Success();
    }

    public void SetDefault(bool value) => IsDefault = value;
}

/// <summary>
/// Saldo de um item/variante em um local. RN-INV-01: só muda por movimento (<see cref="Apply"/>).
/// RN-INV-02: custo médio ponderado recalculado a cada entrada com custo.
/// </summary>
public sealed class StockItem : AggregateRoot<Guid>
{
    private StockItem()
    {
    }

    private StockItem(Guid tenantId, Guid itemId, Guid? variantId, Guid locationId)
        : base(Ids.New(), tenantId)
    {
        ItemId = itemId;
        VariantId = variantId;
        LocationId = locationId;
    }

    public Guid ItemId { get; private set; }

    public Guid? VariantId { get; private set; }

    public Guid LocationId { get; private set; }

    public decimal OnHand { get; private set; }

    public decimal Reserved { get; private set; }

    public decimal Available => OnHand - Reserved;

    public decimal? Minimum { get; private set; }

    public decimal? Maximum { get; private set; }

    public decimal AverageCost { get; private set; }

    /// <summary>Localização física ("Rua 3 / Prateleira B").</summary>
    public string? Bin { get; private set; }

    public bool IsBelowMinimum => Minimum is { } min && OnHand < min;

    public static StockItem Create(Guid tenantId, Guid itemId, Guid? variantId, Guid locationId) => new(tenantId, itemId, variantId, locationId);

    public Result SetLimits(decimal? minimum, decimal? maximum, string? bin)
    {
        if (minimum < 0 || maximum < 0 || (minimum is not null && maximum is not null && maximum < minimum))
        {
            return InventoryErrors.InvalidLimits;
        }

        Minimum = minimum;
        Maximum = maximum;
        Bin = string.IsNullOrWhiteSpace(bin) ? null : bin.Trim();
        return Result.Success();
    }

    /// <summary>Aplica um movimento e devolve o registro para o kardex.</summary>
    public Result<StockMovement> Apply(MovementKind kind, decimal quantity, decimal? unitCost, bool allowNegative, MovementSource source, DateTimeOffset at)
    {
        if (quantity == 0 || decimal.Round(quantity, 3) != quantity)
        {
            return InventoryErrors.InvalidQuantity;
        }

        if (unitCost < 0)
        {
            return InventoryErrors.InvalidCost;
        }

        var after = OnHand + quantity;
        if (quantity < 0 && after < 0 && !allowNegative)
        {
            return InventoryErrors.InsufficientStock;
        }

        var wasBelow = IsBelowMinimum;
        if (quantity > 0 && unitCost is { } cost && IncreasesCost(kind))
        {
            // Saldo zerado ou negativo não contamina o custo: assume o custo da entrada.
            AverageCost = OnHand <= 0 ? cost : decimal.Round(((OnHand * AverageCost) + (quantity * cost)) / after, 4);
        }

        OnHand = after;
        var movement = StockMovement.Record(this, kind, quantity, unitCost ?? AverageCost, source, at);
        Raise(new StockLevelChangedDomainEvent(Id, ItemId, VariantId, LocationId, OnHand, Available));
        if (!wasBelow && IsBelowMinimum)
        {
            Raise(new StockBelowMinimumDomainEvent(Id, ItemId, VariantId, LocationId, OnHand, Minimum!.Value));
        }

        return movement;
    }

    /// <summary>RN-INV-03: pedido online reserva e libera ao cancelar/expirar.</summary>
    public Result Reserve(decimal quantity, bool allowNegative)
    {
        if (quantity <= 0)
        {
            return InventoryErrors.InvalidQuantity;
        }

        if (!allowNegative && Available < quantity)
        {
            return InventoryErrors.InsufficientStock;
        }

        Reserved += quantity;
        return Result.Success();
    }

    public void Release(decimal quantity) => Reserved = Math.Max(0, Reserved - quantity);

    private static bool IncreasesCost(MovementKind kind) => kind is MovementKind.PurchaseIn or MovementKind.InitialBalance or MovementKind.Adjustment or MovementKind.Count or MovementKind.TransferIn;
}

/// <summary>Origem do movimento (documento, motivo, lote/série, quem fez).</summary>
public sealed record MovementSource(string? DocumentType = null, Guid? DocumentId = null, string? Reason = null, Guid? LotId = null, string? Serial = null, Guid? UserId = null, Guid? TransferId = null);

/// <summary>Movimento de estoque (kardex). Imutável depois de gravado.</summary>
public sealed class StockMovement : AggregateRoot<Guid>
{
    private StockMovement()
    {
    }

    private StockMovement(StockItem stock, MovementKind kind, decimal quantity, decimal unitCost, MovementSource source, DateTimeOffset at)
        : base(Ids.New(), stock.TenantId)
    {
        StockItemId = stock.Id;
        ItemId = stock.ItemId;
        VariantId = stock.VariantId;
        LocationId = stock.LocationId;
        Kind = kind;
        Quantity = quantity;
        UnitCost = unitCost;
        BalanceAfter = stock.OnHand;
        AverageCostAfter = stock.AverageCost;
        DocumentType = source.DocumentType;
        DocumentId = source.DocumentId;
        Reason = string.IsNullOrWhiteSpace(source.Reason) ? null : source.Reason.Trim();
        LotId = source.LotId;
        Serial = source.Serial;
        UserId = source.UserId;
        TransferId = source.TransferId;
        OccurredAt = at;
    }

    public Guid StockItemId { get; private set; }

    public Guid ItemId { get; private set; }

    public Guid? VariantId { get; private set; }

    public Guid LocationId { get; private set; }

    public MovementKind Kind { get; private set; }

    public decimal Quantity { get; private set; }

    public decimal UnitCost { get; private set; }

    public decimal BalanceAfter { get; private set; }

    public decimal AverageCostAfter { get; private set; }

    public string? DocumentType { get; private set; }

    public Guid? DocumentId { get; private set; }

    public string? Reason { get; private set; }

    public Guid? LotId { get; private set; }

    public string? Serial { get; private set; }

    public Guid? UserId { get; private set; }

    public Guid? TransferId { get; private set; }

    public DateTimeOffset OccurredAt { get; private set; }

    internal static StockMovement Record(StockItem stock, MovementKind kind, decimal quantity, decimal unitCost, MovementSource source, DateTimeOffset at) =>
        new(stock, kind, quantity, unitCost, source, at);
}

/// <summary>Lote com validade (RN-INV-06: saída por FEFO quando o lote não é informado).</summary>
public sealed class Lot : AggregateRoot<Guid>
{
    private Lot()
    {
    }

    private Lot(Guid tenantId, Guid itemId, Guid? variantId, Guid locationId, string number, DateOnly? manufacturedOn, DateOnly? expiresOn)
        : base(Ids.New(), tenantId)
    {
        ItemId = itemId;
        VariantId = variantId;
        LocationId = locationId;
        Number = number;
        ManufacturedOn = manufacturedOn;
        ExpiresOn = expiresOn;
    }

    public Guid ItemId { get; private set; }

    public Guid? VariantId { get; private set; }

    public Guid LocationId { get; private set; }

    public string Number { get; private set; } = string.Empty;

    public DateOnly? ManufacturedOn { get; private set; }

    public DateOnly? ExpiresOn { get; private set; }

    public decimal Quantity { get; private set; }

    public static Result<Lot> Create(Guid tenantId, Guid itemId, Guid? variantId, Guid locationId, string number, DateOnly? manufacturedOn, DateOnly? expiresOn)
    {
        number = number?.Trim().ToUpperInvariant() ?? string.Empty;
        if (number.Length is 0 or > 40)
        {
            return InventoryErrors.InvalidLot;
        }

        if (manufacturedOn is not null && expiresOn is not null && expiresOn < manufacturedOn)
        {
            return InventoryErrors.InvalidLot;
        }

        return new Lot(tenantId, itemId, variantId, locationId, number, manufacturedOn, expiresOn);
    }

    public Result Change(decimal quantity)
    {
        if (Quantity + quantity < 0)
        {
            return InventoryErrors.InsufficientLot;
        }

        Quantity += quantity;
        return Result.Success();
    }

    /// <summary>
    /// RN-INV-06 — FEFO: consome primeiro o que vence antes (sem validade vai por último, depois por lote mais antigo).
    /// Devolve as parcelas por lote; o que faltar fica de fora (o chamador decide se aceita negativo).
    /// </summary>
    public static IReadOnlyList<(Lot Lot, decimal Quantity)> AllocateFefo(IEnumerable<Lot> lots, decimal quantity)
    {
        var result = new List<(Lot, decimal)>();
        var remaining = quantity;
        foreach (var lot in lots.Where(l => l.Quantity > 0).OrderBy(l => l.ExpiresOn ?? DateOnly.MaxValue).ThenBy(l => l.Id))
        {
            if (remaining <= 0)
            {
                break;
            }

            var take = Math.Min(lot.Quantity, remaining);
            result.Add((lot, take));
            remaining -= take;
        }

        return result;
    }
}

public enum SerialStatus
{
    InStock = 0,
    Sold = 1,
    Warranty = 2,
    Returned = 3,
    Defective = 4,
}

/// <summary>Número de série / IMEI rastreado individualmente.</summary>
public sealed class SerialNumber : AggregateRoot<Guid>
{
    private SerialNumber()
    {
    }

    private SerialNumber(Guid tenantId, Guid itemId, Guid? variantId, Guid locationId, string serial)
        : base(Ids.New(), tenantId)
    {
        ItemId = itemId;
        VariantId = variantId;
        LocationId = locationId;
        Serial = serial;
        Status = SerialStatus.InStock;
    }

    public Guid ItemId { get; private set; }

    public Guid? VariantId { get; private set; }

    public Guid? LocationId { get; private set; }

    public string Serial { get; private set; } = string.Empty;

    public SerialStatus Status { get; private set; }

    public Guid? SaleId { get; private set; }

    public static string NormalizeSerial(string? serial) => new((serial ?? string.Empty).Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());

    public static Result<SerialNumber> Receive(Guid tenantId, Guid itemId, Guid? variantId, Guid locationId, string serial)
    {
        var normalized = NormalizeSerial(serial);
        if (normalized.Length is < 4 or > 40)
        {
            return InventoryErrors.InvalidSerial;
        }

        return new SerialNumber(tenantId, itemId, variantId, locationId, normalized);
    }

    public Result MarkSold(Guid? saleId)
    {
        if (Status != SerialStatus.InStock)
        {
            return InventoryErrors.SerialUnavailable;
        }

        Status = SerialStatus.Sold;
        SaleId = saleId;
        LocationId = null;
        return Result.Success();
    }

    public Result MoveTo(Guid locationId)
    {
        if (Status != SerialStatus.InStock)
        {
            return InventoryErrors.SerialUnavailable;
        }

        LocationId = locationId;
        return Result.Success();
    }

    public Result ReturnToStock(Guid locationId)
    {
        if (Status == SerialStatus.InStock)
        {
            return InventoryErrors.SerialUnavailable;
        }

        Status = SerialStatus.InStock;
        LocationId = locationId;
        SaleId = null;
        return Result.Success();
    }

    public void SetStatus(SerialStatus status) => Status = status;
}

public sealed record StockLevelChangedDomainEvent(Guid StockItemId, Guid ItemId, Guid? VariantId, Guid LocationId, decimal OnHand, decimal Available) : DomainEvent;

public sealed record StockBelowMinimumDomainEvent(Guid StockItemId, Guid ItemId, Guid? VariantId, Guid LocationId, decimal OnHand, decimal Minimum) : DomainEvent;

public static class InventoryErrors
{
    public static readonly Error InvalidLocationName = Error.Validation("inventory.invalid_location", "Informe o nome do local (até 80 caracteres).");
    public static readonly Error DefaultLocationRequired = Error.Validation("inventory.default_location_required", "O local padrão não pode ser desativado. Defina outro como padrão antes.");
    public static readonly Error LocationNotFound = Error.NotFound("inventory.location_not_found", "Local de estoque não encontrado.");
    public static readonly Error LocationInactive = Error.Validation("inventory.location_inactive", "Este local de estoque está desativado.");
    public static readonly Error InvalidQuantity = Error.Validation("inventory.invalid_quantity", "Quantidade inválida (diferente de zero, até 3 casas decimais).");
    public static readonly Error InvalidCost = Error.Validation("inventory.invalid_cost", "Custo não pode ser negativo.");
    public static readonly Error InvalidLimits = Error.Validation("inventory.invalid_limits", "Mínimo e máximo devem ser positivos e o máximo maior que o mínimo.");
    public static readonly Error InsufficientStock = Error.Conflict("inventory.insufficient_stock", "Estoque insuficiente neste local.");
    public static readonly Error InsufficientLot = Error.Conflict("inventory.insufficient_lot", "Quantidade maior que o saldo do lote.");
    public static readonly Error InvalidLot = Error.Validation("inventory.invalid_lot", "Lote inválido (número e datas).");
    public static readonly Error InvalidSerial = Error.Validation("inventory.invalid_serial", "Número de série/IMEI inválido.");
    public static readonly Error SerialDuplicated = Error.Conflict("inventory.serial_duplicated", "Este número de série/IMEI já está em estoque.");
    public static readonly Error SerialUnavailable = Error.Conflict("inventory.serial_unavailable", "Número de série não está disponível para esta operação.");
    public static readonly Error SerialCountMismatch = Error.Validation("inventory.serial_count_mismatch", "Informe um número de série para cada unidade.");
    public static readonly Error ItemNotFound = Error.NotFound("inventory.item_not_found", "Item não encontrado no catálogo.");
    public static readonly Error ItemNotTracked = Error.Validation("inventory.item_not_tracked", "Este item não controla estoque.");
    public static readonly Error SameLocation = Error.Validation("inventory.same_location", "Origem e destino da transferência devem ser diferentes.");
    public static readonly Error KindNotAllowed = Error.Validation("inventory.kind_not_allowed", "Tipo de movimento não permitido por esta operação.");
    public static readonly Error ReasonRequired = Error.Validation("inventory.reason_required", "Informe o motivo do ajuste ou perda.");
    public static readonly Error InvalidSupplierName = Error.Validation("inventory.invalid_supplier_name", "Informe o nome do fornecedor (até 160 caracteres).");
    public static readonly Error InvalidSupplierDocument = Error.Validation("inventory.invalid_supplier_document", "CNPJ/CPF do fornecedor inválido.");
    public static readonly Error InvalidPaymentTerm = Error.Validation("inventory.invalid_payment_term", "Prazo de pagamento deve ficar entre 0 e 365 dias.");
    public static readonly Error SupplierNotFound = Error.NotFound("inventory.supplier_not_found", "Fornecedor não encontrado.");
    public static readonly Error SupplierDuplicated = Error.Conflict("inventory.supplier_duplicated", "Já existe um fornecedor com este CNPJ/CPF.");
    public static readonly Error InvalidLink = Error.Validation("inventory.invalid_link", "Vínculo inválido (código do fornecedor e fator maior que zero).");
    public static readonly Error EntryNotFound = Error.NotFound("inventory.entry_not_found", "Entrada de mercadoria não encontrada.");
    public static readonly Error EntryNotDraft = Error.Conflict("inventory.entry_not_draft", "Esta entrada já foi lançada ou cancelada.");
    public static readonly Error EntryEmpty = Error.Validation("inventory.entry_empty", "Adicione pelo menos um item à entrada.");
    public static readonly Error EntryHasUnlinkedLines = Error.Validation("inventory.entry_unlinked", "Vincule todos os itens da nota ao catálogo antes de lançar.");
    public static readonly Error LineNotFound = Error.NotFound("inventory.line_not_found", "Linha da entrada não encontrada.");
    public static readonly Error InvalidAccessKey = Error.Validation("inventory.invalid_access_key", "A chave de acesso da NF-e tem 44 dígitos.");
    public static readonly Error InvoiceAlreadyImported = Error.Conflict("inventory.invoice_already_imported", "Esta nota fiscal já foi importada.");
    public static readonly Error InvalidXml = Error.Validation("inventory.invalid_xml", "Não foi possível ler o XML da NF-e. Envie o arquivo XML (procNFe) recebido do fornecedor.");
    public static readonly Error CountNotFound = Error.NotFound("inventory.count_not_found", "Inventário não encontrado.");
    public static readonly Error CountClosed = Error.Conflict("inventory.count_closed", "Este inventário já foi aprovado ou cancelado.");
    public static readonly Error CountEmpty = Error.Validation("inventory.count_empty", "Nenhum item foi contado.");
}
