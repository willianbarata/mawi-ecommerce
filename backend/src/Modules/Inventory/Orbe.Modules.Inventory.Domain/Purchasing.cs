using Orbe.SharedKernel.Domain;
using Orbe.SharedKernel.Results;
using Orbe.SharedKernel.ValueObjects;

namespace Orbe.Modules.Inventory.Domain;

/// <summary>Fornecedor (CNPJ/CPF, contatos, prazo de pagamento).</summary>
public sealed class Supplier : AggregateRoot<Guid>
{
    private Supplier()
    {
    }

    private Supplier(Guid tenantId, string name)
        : base(Ids.New(), tenantId)
    {
        Name = name;
        IsActive = true;
    }

    public string Name { get; private set; } = string.Empty;

    public string? TradeName { get; private set; }

    public string? Document { get; private set; }

    public string? Phone { get; private set; }

    public string? Email { get; private set; }

    public string? ContactName { get; private set; }

    public int? PaymentTermDays { get; private set; }

    public string? Notes { get; private set; }

    public bool IsActive { get; private set; }

    public static Result<Supplier> Create(Guid tenantId, string name)
    {
        var supplier = new Supplier(tenantId, string.Empty);
        var r = supplier.Update(name, null, null, null, null, null, null, null, true);
        return r.IsFailure ? r.Error : supplier;
    }

    public Result Update(string name, string? tradeName, string? document, string? phone, string? email, string? contactName, int? paymentTermDays, string? notes, bool isActive)
    {
        name = name?.Trim() ?? string.Empty;
        if (name.Length is 0 or > 160)
        {
            return InventoryErrors.InvalidSupplierName;
        }

        string? doc = null;
        if (!string.IsNullOrWhiteSpace(document))
        {
            var cnpj = Cnpj.Create(document);
            if (cnpj.IsSuccess)
            {
                doc = cnpj.Value.Value;
            }
            else
            {
                var cpf = Cpf.Create(document);
                if (cpf.IsFailure)
                {
                    return InventoryErrors.InvalidSupplierDocument;
                }

                doc = cpf.Value.Value;
            }
        }

        string? normalizedPhone = null;
        if (!string.IsNullOrWhiteSpace(phone))
        {
            var p = Orbe.SharedKernel.ValueObjects.Phone.Create(phone);
            if (p.IsFailure)
            {
                return p.Error;
            }

            normalizedPhone = p.Value.Value;
        }

        string? normalizedEmail = null;
        if (!string.IsNullOrWhiteSpace(email))
        {
            var e = Orbe.SharedKernel.ValueObjects.Email.Create(email);
            if (e.IsFailure)
            {
                return e.Error;
            }

            normalizedEmail = e.Value.Value;
        }

        if (paymentTermDays is < 0 or > 365)
        {
            return InventoryErrors.InvalidPaymentTerm;
        }

        Name = name;
        TradeName = Clean(tradeName);
        Document = doc;
        Phone = normalizedPhone;
        Email = normalizedEmail;
        ContactName = Clean(contactName);
        PaymentTermDays = paymentTermDays;
        Notes = Clean(notes);
        IsActive = isActive;
        return Result.Success();
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

/// <summary>Vínculo memorizado "código do produto no fornecedor → item do catálogo" (CA-INV-01).</summary>
public sealed class SupplierItemLink : AggregateRoot<Guid>
{
    private SupplierItemLink()
    {
    }

    private SupplierItemLink(Guid tenantId, Guid supplierId, string supplierCode, Guid itemId, Guid? variantId, decimal factor)
        : base(Ids.New(), tenantId)
    {
        SupplierId = supplierId;
        SupplierCode = supplierCode;
        ItemId = itemId;
        VariantId = variantId;
        Factor = factor;
    }

    public Guid SupplierId { get; private set; }

    public string SupplierCode { get; private set; } = string.Empty;

    public Guid ItemId { get; private set; }

    public Guid? VariantId { get; private set; }

    /// <summary>Conversão da unidade do fornecedor (ex.: caixa com 12 → 12).</summary>
    public decimal Factor { get; private set; }

    public static Result<SupplierItemLink> Create(Guid tenantId, Guid supplierId, string supplierCode, Guid itemId, Guid? variantId, decimal factor)
    {
        if (string.IsNullOrWhiteSpace(supplierCode) || factor <= 0)
        {
            return InventoryErrors.InvalidLink;
        }

        return new SupplierItemLink(tenantId, supplierId, supplierCode.Trim(), itemId, variantId, factor);
    }

    public Result Change(Guid itemId, Guid? variantId, decimal factor)
    {
        if (factor <= 0)
        {
            return InventoryErrors.InvalidLink;
        }

        ItemId = itemId;
        VariantId = variantId;
        Factor = factor;
        return Result.Success();
    }
}

public enum PurchaseEntryStatus
{
    Draft = 0,
    Posted = 1,
    Cancelled = 2,
}

/// <summary>Entrada de mercadoria (manual ou pelo XML da NF-e do fornecedor).</summary>
public sealed class PurchaseEntry : AggregateRoot<Guid>
{
    private readonly List<PurchaseEntryLine> _lines = [];

    private PurchaseEntry()
    {
    }

    private PurchaseEntry(Guid tenantId, Guid locationId, Guid? supplierId)
        : base(Ids.New(), tenantId)
    {
        LocationId = locationId;
        SupplierId = supplierId;
        Status = PurchaseEntryStatus.Draft;
    }

    public Guid LocationId { get; private set; }

    public Guid? SupplierId { get; private set; }

    public string? InvoiceNumber { get; private set; }

    public string? InvoiceSeries { get; private set; }

    /// <summary>Chave de acesso da NF-e (44 dígitos) — impede importar a mesma nota duas vezes.</summary>
    public string? AccessKey { get; private set; }

    public DateTimeOffset? IssuedAt { get; private set; }

    public decimal Freight { get; private set; }

    public decimal OtherCosts { get; private set; }

    public string? Notes { get; private set; }

    public PurchaseEntryStatus Status { get; private set; }

    public DateTimeOffset? PostedAt { get; private set; }

    public IReadOnlyList<PurchaseEntryLine> Lines => _lines;

    public decimal ProductsTotal => _lines.Sum(l => l.Total);

    public decimal Total => ProductsTotal + Freight + OtherCosts;

    public bool AllLinked => _lines.All(l => l.ItemId is not null);

    public static PurchaseEntry Create(Guid tenantId, Guid locationId, Guid? supplierId) => new(tenantId, locationId, supplierId);

    public Result SetInvoice(string? number, string? series, string? accessKey, DateTimeOffset? issuedAt, decimal freight, decimal otherCosts, string? notes)
    {
        if (Status != PurchaseEntryStatus.Draft)
        {
            return InventoryErrors.EntryNotDraft;
        }

        var key = accessKey is null ? null : new string(accessKey.Where(char.IsDigit).ToArray());
        if (key is not null && key.Length != 44)
        {
            return InventoryErrors.InvalidAccessKey;
        }

        if (freight < 0 || otherCosts < 0)
        {
            return InventoryErrors.InvalidCost;
        }

        InvoiceNumber = string.IsNullOrWhiteSpace(number) ? null : number.Trim();
        InvoiceSeries = string.IsNullOrWhiteSpace(series) ? null : series.Trim();
        AccessKey = key;
        IssuedAt = issuedAt?.ToUniversalTime();
        Freight = freight;
        OtherCosts = otherCosts;
        Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        return Result.Success();
    }

    public Result<PurchaseEntryLine> AddLine(string? supplierCode, string description, string? barcode, string? ncm, string? unit, decimal quantity, decimal unitCost, string? lotNumber = null, DateOnly? lotExpiresOn = null, DateOnly? lotManufacturedOn = null)
    {
        if (Status != PurchaseEntryStatus.Draft)
        {
            return InventoryErrors.EntryNotDraft;
        }

        if (quantity <= 0)
        {
            return InventoryErrors.InvalidQuantity;
        }

        if (unitCost < 0)
        {
            return InventoryErrors.InvalidCost;
        }

        var line = new PurchaseEntryLine(supplierCode, description, barcode, ncm, unit, quantity, unitCost, lotNumber, lotExpiresOn, lotManufacturedOn);
        _lines.Add(line);
        return line;
    }

    public Result Link(Guid lineId, Guid itemId, Guid? variantId, decimal factor)
    {
        if (Status != PurchaseEntryStatus.Draft)
        {
            return InventoryErrors.EntryNotDraft;
        }

        var line = _lines.FirstOrDefault(l => l.Id == lineId);
        if (line is null)
        {
            return InventoryErrors.LineNotFound;
        }

        if (factor <= 0)
        {
            return InventoryErrors.InvalidLink;
        }

        line.LinkTo(itemId, variantId, factor);
        return Result.Success();
    }

    public Result RemoveLine(Guid lineId)
    {
        if (Status != PurchaseEntryStatus.Draft)
        {
            return InventoryErrors.EntryNotDraft;
        }

        return _lines.RemoveAll(l => l.Id == lineId) > 0 ? Result.Success() : InventoryErrors.LineNotFound;
    }

    /// <summary>
    /// Custo unitário de entrada por linha, já na unidade do estoque e com frete/outras despesas rateados
    /// proporcionalmente ao valor dos produtos.
    /// </summary>
    public decimal LandedUnitCost(PurchaseEntryLine line)
    {
        var extra = Freight + OtherCosts;
        var share = ProductsTotal == 0 ? 0 : extra * (line.Total / ProductsTotal);
        var stockQuantity = line.Quantity * line.Factor;
        return stockQuantity == 0 ? 0 : decimal.Round((line.Total + share) / stockQuantity, 4);
    }

    public Result MarkPosted(DateTimeOffset at)
    {
        if (Status != PurchaseEntryStatus.Draft)
        {
            return InventoryErrors.EntryNotDraft;
        }

        if (_lines.Count == 0)
        {
            return InventoryErrors.EntryEmpty;
        }

        if (!AllLinked)
        {
            return InventoryErrors.EntryHasUnlinkedLines;
        }

        Status = PurchaseEntryStatus.Posted;
        PostedAt = at;
        return Result.Success();
    }

    public Result Cancel()
    {
        if (Status != PurchaseEntryStatus.Draft)
        {
            return InventoryErrors.EntryNotDraft;
        }

        Status = PurchaseEntryStatus.Cancelled;
        return Result.Success();
    }
}

public sealed class PurchaseEntryLine : Entity<Guid>
{
    private PurchaseEntryLine()
    {
    }

    internal PurchaseEntryLine(string? supplierCode, string description, string? barcode, string? ncm, string? unit, decimal quantity, decimal unitCost, string? lotNumber, DateOnly? lotExpiresOn, DateOnly? lotManufacturedOn)
        : base(Ids.New())
    {
        SupplierCode = string.IsNullOrWhiteSpace(supplierCode) ? null : supplierCode.Trim();
        Description = (description ?? string.Empty).Trim();
        Barcode = string.IsNullOrWhiteSpace(barcode) || barcode.Trim().Equals("SEM GTIN", StringComparison.OrdinalIgnoreCase) ? null : barcode.Trim();
        Ncm = string.IsNullOrWhiteSpace(ncm) ? null : ncm.Trim();
        Unit = string.IsNullOrWhiteSpace(unit) ? null : unit.Trim().ToUpperInvariant();
        Quantity = quantity;
        UnitCost = unitCost;
        Factor = 1;
        LotNumber = string.IsNullOrWhiteSpace(lotNumber) ? null : lotNumber.Trim().ToUpperInvariant();
        LotExpiresOn = lotExpiresOn;
        LotManufacturedOn = lotManufacturedOn;
    }

    public string? SupplierCode { get; private set; }

    public string Description { get; private set; } = string.Empty;

    public string? Barcode { get; private set; }

    public string? Ncm { get; private set; }

    public string? Unit { get; private set; }

    public decimal Quantity { get; private set; }

    public decimal UnitCost { get; private set; }

    public decimal Total => decimal.Round(Quantity * UnitCost, 2);

    public Guid? ItemId { get; private set; }

    public Guid? VariantId { get; private set; }

    public decimal Factor { get; private set; }

    /// <summary>Vínculo veio da memória do fornecedor (não precisou de ação do usuário).</summary>
    public bool AutoLinked { get; private set; }

    public string? LotNumber { get; private set; }

    public DateOnly? LotExpiresOn { get; private set; }

    public DateOnly? LotManufacturedOn { get; private set; }

    internal void LinkTo(Guid itemId, Guid? variantId, decimal factor, bool auto = false)
    {
        ItemId = itemId;
        VariantId = variantId;
        Factor = factor;
        AutoLinked = auto;
    }

    public void AutoLink(Guid itemId, Guid? variantId, decimal factor) => LinkTo(itemId, variantId, factor, true);
}

public enum CountStatus
{
    Open = 0,
    Approved = 1,
    Cancelled = 2,
}

/// <summary>
/// Inventário (contagem) por local. Contagem cega esconde o saldo esperado de quem conta.
/// CA-INV-03: divergência só vira ajuste depois de aprovada.
/// </summary>
public sealed class InventoryCount : AggregateRoot<Guid>
{
    private readonly List<InventoryCountLine> _lines = [];

    private InventoryCount()
    {
    }

    private InventoryCount(Guid tenantId, Guid locationId, string name, bool blind)
        : base(Ids.New(), tenantId)
    {
        LocationId = locationId;
        Name = name;
        Blind = blind;
        Status = CountStatus.Open;
    }

    public Guid LocationId { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public bool Blind { get; private set; }

    public CountStatus Status { get; private set; }

    public Guid? ApprovedBy { get; private set; }

    public DateTimeOffset? ApprovedAt { get; private set; }

    public IReadOnlyList<InventoryCountLine> Lines => _lines;

    public static Result<InventoryCount> Open(Guid tenantId, Guid locationId, string? name, bool blind, IEnumerable<(Guid ItemId, Guid? VariantId, decimal Expected)> snapshot)
    {
        var count = new InventoryCount(tenantId, locationId, string.IsNullOrWhiteSpace(name) ? "Inventário" : name.Trim(), blind);
        foreach (var (itemId, variantId, expected) in snapshot)
        {
            count._lines.Add(new InventoryCountLine(itemId, variantId, expected));
        }

        return count;
    }

    /// <summary>Registra a contagem. <paramref name="add"/> soma (leitor/câmera bipando várias vezes).</summary>
    public Result Record(Guid itemId, Guid? variantId, decimal counted, bool add)
    {
        if (Status != CountStatus.Open)
        {
            return InventoryErrors.CountClosed;
        }

        if (counted < 0 || decimal.Round(counted, 3) != counted)
        {
            return InventoryErrors.InvalidQuantity;
        }

        var line = _lines.FirstOrDefault(l => l.ItemId == itemId && l.VariantId == variantId);
        if (line is null)
        {
            // Item achado na prateleira sem saldo no sistema.
            line = new InventoryCountLine(itemId, variantId, 0);
            _lines.Add(line);
        }

        line.SetCounted(add ? (line.Counted ?? 0) + counted : counted);
        return Result.Success();
    }

    /// <summary>Divergências contadas (itens não contados ficam de fora — não zeram o saldo).</summary>
    public IReadOnlyList<InventoryCountLine> Divergences => _lines.Where(l => l.Counted is not null && l.Difference != 0).ToList();

    public Result Approve(Guid? userId, DateTimeOffset at)
    {
        if (Status != CountStatus.Open)
        {
            return InventoryErrors.CountClosed;
        }

        if (_lines.All(l => l.Counted is null))
        {
            return InventoryErrors.CountEmpty;
        }

        Status = CountStatus.Approved;
        ApprovedBy = userId;
        ApprovedAt = at;
        return Result.Success();
    }

    public Result Cancel()
    {
        if (Status != CountStatus.Open)
        {
            return InventoryErrors.CountClosed;
        }

        Status = CountStatus.Cancelled;
        return Result.Success();
    }
}

public sealed class InventoryCountLine : Entity<Guid>
{
    private InventoryCountLine()
    {
    }

    internal InventoryCountLine(Guid itemId, Guid? variantId, decimal expected)
        : base(Ids.New())
    {
        ItemId = itemId;
        VariantId = variantId;
        Expected = expected;
    }

    public Guid ItemId { get; private set; }

    public Guid? VariantId { get; private set; }

    /// <summary>Saldo do sistema no momento em que o inventário foi aberto.</summary>
    public decimal Expected { get; private set; }

    public decimal? Counted { get; private set; }

    public decimal Difference => (Counted ?? Expected) - Expected;

    internal void SetCounted(decimal counted) => Counted = counted;
}
