using System.Text.RegularExpressions;
using Mawi.SharedKernel.Domain;
using Mawi.SharedKernel.Results;
using Mawi.SharedKernel.ValueObjects;

namespace Mawi.Modules.Catalog.Domain;

public enum ItemType
{
    Product = 0,
    Service = 1,
    Kit = 2,
    Ingredient = 3,
}

public enum ItemStatus
{
    Active = 0,
    Inactive = 1,
    Draft = 2,
}

/// <summary>Unidades de medida suportadas (docs/20 §20.4).</summary>
public static class Units
{
    public static readonly string[] All = ["UN", "KG", "G", "L", "ML", "M", "M2", "M3", "CX", "PCT", "PAR", "HR", "DZ"];

    public static bool IsFractionalByNature(string unit) => unit is "KG" or "G" or "L" or "ML" or "M" or "M2" or "M3" or "HR";
}

/// <summary>Dados fiscais do item (NCM, CEST, CFOP, origem, CST/CSOSN, serviço LC 116, classificação CBS/IBS).</summary>
public sealed record FiscalData(string? Ncm, string? Cest, string? Cfop, int Origin, string? TaxCode, string? ServiceCode, string? CbsIbsClass)
{
    // Nova instância a cada uso: o EF não aceita a mesma instância owned em duas entidades.
    public static FiscalData Empty => new(null, null, null, 0, null, null, null);

    public Result Validate()
    {
        if (Ncm is not null && !Regex.IsMatch(Ncm, "^[0-9]{8}$"))
        {
            return CatalogErrors.InvalidNcm;
        }

        if (Cest is not null && !Regex.IsMatch(Cest, "^[0-9]{7}$"))
        {
            return CatalogErrors.InvalidCest;
        }

        if (Cfop is not null && !Regex.IsMatch(Cfop, "^[1-7][0-9]{3}$"))
        {
            return CatalogErrors.InvalidCfop;
        }

        return Origin is < 0 or > 8 ? CatalogErrors.InvalidOrigin : Result.Success();
    }
}

/// <summary>Regras de agenda do serviço (usadas pelo módulo Agendamento).</summary>
public sealed record ServiceSettings(int DurationMinutes, int BufferBeforeMinutes, int BufferAfterMinutes, bool RequiresDeposit, int? ReturnInDays);

/// <summary>Aplicação veicular (perfil autopeças): marca, modelo, faixa de anos e motor.</summary>
public sealed record VehicleApplication(string Make, string Model, int? YearFrom, int? YearTo, string? Engine);

/// <summary>Componente de kit/combo: baixa estoque do componente (RN-CAT-06).</summary>
public sealed record KitComponent(Guid ItemId, decimal Quantity, bool Selectable);

public sealed record PriceChange(DateTimeOffset At, Guid? VariantId, decimal From, decimal To, Guid? ByUserId);

/// <summary>Variação de grade (ex.: Tamanho=M, Cor=Azul) com SKU, código de barras e preço próprios opcionais.</summary>
public sealed class Variant : Entity<Guid>
{
    private Variant()
    {
    }

    internal Variant(IReadOnlyDictionary<string, string> attributes, string? sku, decimal? price)
        : base(Ids.New())
    {
        Attributes = new Dictionary<string, string>(attributes);
        Label = string.Join(" / ", attributes.Values);
        Sku = sku;
        Price = price;
        IsActive = true;
    }

    public Dictionary<string, string> Attributes { get; private set; } = [];

    public string? Sku { get; private set; }

    public string? Barcode { get; private set; }

    /// <summary>Nulo = usa o preço do item.</summary>
    public decimal? Price { get; private set; }

    public bool IsActive { get; private set; }

    /// <summary>
    /// "P / Azul" na ordem em que os atributos foram informados. Gravado na criação: o jsonb dos atributos
    /// reordena as chaves (por tamanho), então o rótulo não pode ser derivado deles depois.
    /// </summary>
    public string Label { get; private set; } = string.Empty;

    internal void Update(string? sku, string? barcode, decimal? price, bool active)
    {
        Sku = string.IsNullOrWhiteSpace(sku) ? null : sku.Trim().ToUpperInvariant();
        Barcode = string.IsNullOrWhiteSpace(barcode) ? null : barcode.Trim();
        Price = price;
        IsActive = active;
    }
}

/// <summary>
/// Item de catálogo (docs/20 §20.4): cadastro único de tudo que se vende — produto, serviço, kit e insumo —
/// lido por PDV, loja, cardápio, agenda e OS.
/// </summary>
public sealed partial class CatalogItem : AggregateRoot<Guid>
{
    public const int NameMaxLength = 160;
    public const int MaxVariants = 200;

    private List<Variant> _variants = [];
    private List<string> _barcodes = [];
    private List<string> _channels = [];
    private List<string> _tags = [];
    private List<string> _images = [];
    private List<Guid> _modifierGroupIds = [];
    private List<VehicleApplication> _vehicleApplications = [];
    private List<string> _crossReferences = [];
    private List<KitComponent> _kitComponents = [];
    private List<PriceChange> _priceHistory = [];
    private Dictionary<string, string> _customFields = [];

    private CatalogItem()
    {
    }

    private CatalogItem(Guid tenantId, ItemType type, string name, string? sku, decimal price, string unit)
        : base(Ids.New(), tenantId)
    {
        Type = type;
        Name = name;
        Slug = Mawi.SharedKernel.ValueObjects.Slug.From(name).Value;
        Sku = sku;
        Price = price;
        Unit = unit;
        Fractional = Units.IsFractionalByNature(unit);
        Status = ItemStatus.Active;
        TrackStock = type is ItemType.Product or ItemType.Ingredient;
        Fiscal = FiscalData.Empty;
        _channels = type switch
        {
            ItemType.Service => ["pos", "scheduling", "serviceorders"],
            ItemType.Ingredient => [],
            _ => ["pos", "ecommerce", "menu"],
        };
    }

    public ItemType Type { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public string Slug { get; private set; } = string.Empty;

    public string? Sku { get; private set; }

    public string? ShortDescription { get; private set; }

    public string? Description { get; private set; }

    public Guid? CategoryId { get; private set; }

    public Guid? BrandId { get; private set; }

    public string Unit { get; private set; } = "UN";

    /// <summary>Permite quantidade decimal (kg, m, granel).</summary>
    public bool Fractional { get; private set; }

    /// <summary>Preço base (até 4 casas — docs/11 §4).</summary>
    public decimal Price { get; private set; }

    public decimal? CostPrice { get; private set; }

    /// <summary>Preço "de" para exibir promoção na vitrine.</summary>
    public decimal? CompareAtPrice { get; private set; }

    public ItemStatus Status { get; private set; }

    public bool TrackStock { get; private set; }

    public FiscalData Fiscal { get; private set; } = FiscalData.Empty;

    public ServiceSettings? Service { get; private set; }

    public decimal? WeightKg { get; private set; }

    public IReadOnlyList<Variant> Variants => _variants;

    public IReadOnlyList<string> Barcodes => _barcodes;

    public IReadOnlyList<string> Channels => _channels;

    public IReadOnlyList<string> Tags => _tags;

    public IReadOnlyList<string> Images => _images;

    public IReadOnlyList<Guid> ModifierGroupIds => _modifierGroupIds;

    public IReadOnlyList<VehicleApplication> VehicleApplications => _vehicleApplications;

    public IReadOnlyList<string> CrossReferences => _crossReferences;

    public IReadOnlyList<KitComponent> KitComponents => _kitComponents;

    public IReadOnlyList<PriceChange> PriceHistory => _priceHistory;

    public IReadOnlyDictionary<string, string> CustomFields => _customFields;

    public static Result<CatalogItem> Create(Guid tenantId, ItemType type, string name, string? sku, decimal price, string unit = "UN")
    {
        var validation = ValidateBasics(name, price, unit);
        if (validation.IsFailure)
        {
            return validation.Error;
        }

        var item = new CatalogItem(tenantId, type, name.Trim(), NormalizeSku(sku), price, unit.ToUpperInvariant());
        if (type == ItemType.Service)
        {
            item.Service = new ServiceSettings(30, 0, 0, false, null);
        }

        item.Raise(new CatalogItemCreated(item.Id, item.Name, item.Type));
        return item;
    }

    public Result UpdateDetails(
        string name,
        string? sku,
        string? shortDescription,
        string? description,
        Guid? categoryId,
        Guid? brandId,
        string unit,
        bool fractional,
        bool trackStock,
        decimal? weightKg,
        IEnumerable<string> tags)
    {
        var validation = ValidateBasics(name, Price, unit);
        if (validation.IsFailure)
        {
            return validation;
        }

        Name = name.Trim();
        Slug = Mawi.SharedKernel.ValueObjects.Slug.From(Name).Value;
        Sku = NormalizeSku(sku);
        ShortDescription = Clean(shortDescription, 300);
        Description = Clean(description, 5000);
        CategoryId = categoryId;
        BrandId = brandId;
        Unit = unit.ToUpperInvariant();
        Fractional = fractional;
        TrackStock = Type is ItemType.Service ? false : trackStock;
        WeightKg = weightKg;
        _tags = tags.Select(t => t.Trim().ToLowerInvariant()).Where(t => t.Length > 0).Distinct().Take(30).ToList();
        return Result.Success();
    }

    /// <summary>RN-CAT-04: toda alteração de preço fica no histórico (quem, quando, de/para).</summary>
    public Result ChangePrice(decimal price, decimal? costPrice, decimal? compareAtPrice, DateTimeOffset now, Guid? userId)
    {
        if (price < 0 || costPrice < 0 || compareAtPrice < 0)
        {
            return CatalogErrors.NegativePrice;
        }

        if (decimal.Round(price, 4) != price)
        {
            return CatalogErrors.PricePrecision;
        }

        if (price != Price)
        {
            _priceHistory.Add(new PriceChange(now, null, Price, price, userId));
            Raise(new CatalogItemPriceChanged(Id, null, Price, price));
            Price = price;
        }

        CostPrice = costPrice;
        CompareAtPrice = compareAtPrice;
        return Result.Success();
    }

    public Result SetFiscal(FiscalData fiscal)
    {
        var validation = fiscal.Validate();
        if (validation.IsFailure)
        {
            return validation;
        }

        Fiscal = fiscal;
        return Result.Success();
    }

    public Result SetService(ServiceSettings settings)
    {
        if (Type != ItemType.Service)
        {
            return CatalogErrors.NotAService;
        }

        if (settings.DurationMinutes is < 5 or > 1440 || settings.BufferBeforeMinutes < 0 || settings.BufferAfterMinutes < 0)
        {
            return CatalogErrors.InvalidDuration;
        }

        Service = settings;
        return Result.Success();
    }

    public Result SetBarcodes(IEnumerable<string> barcodes)
    {
        var list = barcodes.Select(b => b.Trim()).Where(b => b.Length > 0).Distinct().ToList();
        if (list.Any(b => b.Length > 30 || !b.All(char.IsLetterOrDigit)))
        {
            return CatalogErrors.InvalidBarcode;
        }

        _barcodes = list;
        return Result.Success();
    }

    public Result SetChannels(IEnumerable<string> channels)
    {
        var list = channels.Distinct().ToList();
        if (list.Any(c => !Contracts.SalesChannels.All.Contains(c)))
        {
            return CatalogErrors.InvalidChannel;
        }

        _channels = list;
        return Result.Success();
    }

    public void SetImages(IEnumerable<string> urls) => _images = urls.Where(u => !string.IsNullOrWhiteSpace(u)).Take(20).ToList();

    public void SetModifierGroups(IEnumerable<Guid> groupIds) => _modifierGroupIds = groupIds.Distinct().ToList();

    public void SetVehicleApplications(IEnumerable<VehicleApplication> applications) =>
        _vehicleApplications = applications
            .Select(a => a with { Make = a.Make.Trim(), Model = a.Model.Trim(), Engine = a.Engine?.Trim() })
            .ToList();

    public void SetCrossReferences(IEnumerable<string> codes) =>
        _crossReferences = codes.Select(c => NormalizeCode(c)).Where(c => c.Length > 0).Distinct().ToList();

    public Result SetKitComponents(IEnumerable<KitComponent> components)
    {
        if (Type != ItemType.Kit)
        {
            return CatalogErrors.NotAKit;
        }

        var list = components.ToList();
        if (list.Any(c => c.Quantity <= 0 || c.ItemId == Id))
        {
            return CatalogErrors.InvalidKit;
        }

        _kitComponents = list;
        return Result.Success();
    }

    public void SetCustomFields(IReadOnlyDictionary<string, string> values) =>
        _customFields = values.Where(kv => !string.IsNullOrWhiteSpace(kv.Value)).ToDictionary(kv => kv.Key, kv => kv.Value.Trim());

    /// <summary>
    /// CA-CAT-01: gera a grade como produto cartesiano dos atributos (Tamanho {P,M,G} × Cor {Azul,Preto} = 6),
    /// com SKU "BASE-P-AZU". Variações existentes com os mesmos atributos são mantidas.
    /// </summary>
    public Result<IReadOnlyList<Variant>> GenerateGrid(IReadOnlyList<(string Attribute, IReadOnlyList<string> Values)> attributes)
    {
        // Serviço pode ter variação (porte do pet, tamanho do veículo — RN-SCH-06); kit não (componentes movem o estoque).
        if (Type is ItemType.Kit)
        {
            return CatalogErrors.NoVariantsForType;
        }

        if (attributes.Count == 0 || attributes.Any(a => string.IsNullOrWhiteSpace(a.Attribute) || a.Values.Count == 0))
        {
            return CatalogErrors.InvalidGrid;
        }

        IEnumerable<Dictionary<string, string>> combinations = [new Dictionary<string, string>()];
        foreach (var (attribute, values) in attributes)
        {
            var name = attribute.Trim();
            combinations = combinations.SelectMany(c => values.Select(v => new Dictionary<string, string>(c) { [name] = v.Trim() }));
        }

        var all = combinations.ToList();
        if (all.Count > MaxVariants)
        {
            return CatalogErrors.GridTooLarge;
        }

        var created = new List<Variant>();
        foreach (var combination in all)
        {
            if (_variants.Any(v => v.Attributes.Count == combination.Count && combination.All(kv => v.Attributes.TryGetValue(kv.Key, out var value) && value == kv.Value)))
            {
                continue;
            }

            var sku = Sku is null ? null : $"{Sku}-{string.Join('-', combination.Values.Select(Abbreviate))}";
            var variant = new Variant(combination, sku, null);
            _variants.Add(variant);
            created.Add(variant);
        }

        return created;
    }

    /// <summary>
    /// RN-CAT-08: acrescenta uma única combinação (importação), sem o produto cartesiano de <see cref="GenerateGrid"/>.
    /// Combinação que já existe é devolvida como está.
    /// </summary>
    public Result<Variant> AddVariant(IReadOnlyDictionary<string, string> attributes, string? sku, string? barcode, decimal? price)
    {
        if (Type is ItemType.Kit)
        {
            return CatalogErrors.NoVariantsForType;
        }

        if (attributes.Count == 0 || attributes.Any(a => string.IsNullOrWhiteSpace(a.Key) || string.IsNullOrWhiteSpace(a.Value)))
        {
            return CatalogErrors.InvalidGrid;
        }

        if (price < 0)
        {
            return CatalogErrors.NegativePrice;
        }

        if (FindVariant(attributes) is { } existing)
        {
            return existing;
        }

        if (_variants.Count >= MaxVariants)
        {
            return CatalogErrors.GridTooLarge;
        }

        var variant = new Variant(attributes, null, price);
        variant.Update(sku, barcode, price, true);
        _variants.Add(variant);
        return variant;
    }

    /// <summary>Variação com exatamente estes atributos (sem diferenciar maiúsculas).</summary>
    public Variant? FindVariant(IReadOnlyDictionary<string, string> attributes) =>
        _variants.FirstOrDefault(v => v.Attributes.Count == attributes.Count
            && attributes.All(a => v.Attributes.TryGetValue(a.Key, out var value) && string.Equals(value, a.Value, StringComparison.OrdinalIgnoreCase)));

    /// <summary>RN-CAT-09: SKU da variação com o valor inteiro ("MB05" + "19/20" = "MB05-19-20").</summary>
    public static string VariantSku(string sku, IEnumerable<string> values)
    {
        var parts = values.Select(v => string.Join('-', new string(Normalize.RemoveDiacritics(v).ToUpperInvariant().Select(c => char.IsLetterOrDigit(c) ? c : ' ').ToArray())
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)));
        return $"{sku.Trim().ToUpperInvariant()}-{string.Join('-', parts)}";
    }

    public Result UpdateVariant(Guid variantId, string? sku, string? barcode, decimal? price, bool active, DateTimeOffset now, Guid? userId)
    {
        var variant = _variants.FirstOrDefault(v => v.Id == variantId);
        if (variant is null)
        {
            return CatalogErrors.VariantNotFound;
        }

        if (price < 0)
        {
            return CatalogErrors.NegativePrice;
        }

        if (price != variant.Price && price is not null)
        {
            _priceHistory.Add(new PriceChange(now, variantId, variant.Price ?? Price, price.Value, userId));
            Raise(new CatalogItemPriceChanged(Id, variantId, variant.Price ?? Price, price.Value));
        }

        variant.Update(sku, barcode, price, active);
        return Result.Success();
    }

    public decimal PriceOf(Guid? variantId) =>
        variantId is { } id && _variants.FirstOrDefault(v => v.Id == id) is { Price: { } p } ? p : Price;

    /// <summary>RN-CAT-03: item com vendas não é excluído, só inativado.</summary>
    public void Deactivate()
    {
        Status = ItemStatus.Inactive;
        MarkUpdated();
    }

    /// <summary>Cadastro ainda não publicado: fica fora da loja, do cardápio e do PDV.</summary>
    public void MarkDraft() => Status = ItemStatus.Draft;

    public void Activate()
    {
        Status = ItemStatus.Active;
        MarkUpdated();
    }

    /// <summary>
    /// Sinaliza que o item mudou (para vitrine, cardápio e PDV invalidarem cache).
    /// Um único evento por gravação; item recém-criado já tem o seu evento de criação.
    /// </summary>
    public void MarkUpdated()
    {
        if (DomainEvents.Any(e => e is CatalogItemCreated or CatalogItemUpdated))
        {
            return;
        }

        Raise(new CatalogItemUpdated(Id, Name, Status));
    }

    /// <summary>Código normalizado para busca (OEM, fabricante, similares): só letras e dígitos em maiúsculas.</summary>
    public static string NormalizeCode(string code) => new(code.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());

    private static string Abbreviate(string value)
    {
        var plain = Normalize.RemoveDiacritics(value).ToUpperInvariant().Replace(" ", string.Empty, StringComparison.Ordinal);
        return plain.Length <= 3 ? plain : plain[..3];
    }

    private static string? NormalizeSku(string? sku) => string.IsNullOrWhiteSpace(sku) ? null : sku.Trim().ToUpperInvariant();

    private static string? Clean(string? text, int max) =>
        string.IsNullOrWhiteSpace(text) ? null : text.Trim().Length > max ? text.Trim()[..max] : text.Trim();

    private static Result ValidateBasics(string name, decimal price, string unit)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > NameMaxLength)
        {
            return CatalogErrors.InvalidName;
        }

        if (price < 0)
        {
            return CatalogErrors.NegativePrice;
        }

        return Units.All.Contains(unit.ToUpperInvariant()) ? Result.Success() : CatalogErrors.InvalidUnit;
    }
}

public sealed record CatalogItemCreated(Guid ItemId, string Name, ItemType Type) : DomainEvent;

public sealed record CatalogItemPriceChanged(Guid ItemId, Guid? VariantId, decimal OldPrice, decimal NewPrice) : DomainEvent;

public sealed record CatalogItemUpdated(Guid ItemId, string Name, ItemStatus Status) : DomainEvent;

/// <summary>Categoria em árvore (até 3 níveis).</summary>
public sealed class Category : AggregateRoot<Guid>
{
    private Category()
    {
    }

    private Category(Guid tenantId, string name, Guid? parentId, int order)
        : base(Ids.New(), tenantId)
    {
        Name = name;
        ParentId = parentId;
        Order = order;
        Slug = Mawi.SharedKernel.ValueObjects.Slug.From(name).Value;
        IsActive = true;
    }

    public string Name { get; private set; } = string.Empty;

    public string Slug { get; private set; } = string.Empty;

    public Guid? ParentId { get; private set; }

    public int Order { get; private set; }

    public bool IsActive { get; private set; }

    public string? ImageUrl { get; private set; }

    public static Result<Category> Create(Guid tenantId, string name, Guid? parentId, int order = 0) =>
        string.IsNullOrWhiteSpace(name) || name.Trim().Length > 80
            ? CatalogErrors.InvalidName
            : new Category(tenantId, name.Trim(), parentId, order);

    public Result Update(string name, Guid? parentId, int order, bool active, string? imageUrl)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 80)
        {
            return CatalogErrors.InvalidName;
        }

        if (parentId == Id)
        {
            return CatalogErrors.CategoryCycle;
        }

        Name = name.Trim();
        Slug = Mawi.SharedKernel.ValueObjects.Slug.From(Name).Value;
        ParentId = parentId;
        Order = order;
        IsActive = active;
        ImageUrl = string.IsNullOrWhiteSpace(imageUrl) ? null : imageUrl;
        return Result.Success();
    }
}

public sealed class Brand : AggregateRoot<Guid>
{
    private Brand()
    {
    }

    private Brand(Guid tenantId, string name)
        : base(Ids.New(), tenantId) => Name = name;

    public string Name { get; private set; } = string.Empty;

    public static Result<Brand> Create(Guid tenantId, string name) =>
        string.IsNullOrWhiteSpace(name) || name.Trim().Length > 80 ? CatalogErrors.InvalidName : new Brand(tenantId, name.Trim());
}

public enum ModifierPricing
{
    /// <summary>Soma dos complementos escolhidos.</summary>
    Sum = 0,

    /// <summary>Maior preço entre os escolhidos (pizza meio a meio "pelo maior").</summary>
    Highest = 1,

    /// <summary>Média dos escolhidos (pizza "pela média").</summary>
    Average = 2,
}

/// <summary>Preço do complemento numa variação (pizza: o sabor custa diferente na broto e na família).</summary>
public sealed record ModifierVariantPrice(Guid VariantId, decimal Price);

/// <summary>Quantidade máxima de escolhas do grupo numa variação (pizza broto: 1 sabor; família: até 4).</summary>
public sealed record ModifierVariantLimit(Guid VariantId, int Max);

public enum ModifierGroupKind
{
    Standard = 0,

    /// <summary>Sabores de pizza (F5-BE-03): até 4 por pizza, exibidos como frações.</summary>
    PizzaFlavors = 1,
}

public sealed record Modifier(Guid Id, string Name, decimal Price, Guid? LinkedItemId, bool Available, IReadOnlyList<ModifierVariantPrice>? VariantPrices = null)
{
    public decimal PriceFor(Guid? variantId) =>
        variantId is { } v && VariantPrices?.FirstOrDefault(p => p.VariantId == v) is { } vp ? vp.Price : Price;
}

/// <summary>Grupo de complementos (docs/20 §20.4 e docs/31): "Escolha a borda", "Sabores", "Adicionais".</summary>
public sealed class ModifierGroup : AggregateRoot<Guid>
{
    public const int MaxPizzaFlavors = 4;

    private List<Modifier> _options = [];

    private List<ModifierVariantLimit> _sizeLimits = [];

    private ModifierGroup()
    {
    }

    private ModifierGroup(Guid tenantId, string name)
        : base(Ids.New(), tenantId) => Name = name;

    public string Name { get; private set; } = string.Empty;

    public int Min { get; private set; }

    public int Max { get; private set; } = 1;

    public bool AllowRepeat { get; private set; }

    public ModifierPricing Pricing { get; private set; }

    public IReadOnlyList<Modifier> Options => _options;

    public ModifierGroupKind Kind { get; private set; }

    public IReadOnlyList<ModifierVariantLimit> VariantLimits => _sizeLimits;

    public bool Required => Min > 0;

    /// <summary>Máximo de escolhas na variação (tamanho) — o do grupo quando não há limite próprio.</summary>
    public int MaxFor(Guid? variantId) =>
        variantId is { } v && _sizeLimits.FirstOrDefault(l => l.VariantId == v) is { } limit ? limit.Max : Max;

    /// <summary>F5-BE-03: tipo do grupo (sabores de pizza) e limites por tamanho.</summary>
    public Result Configure(ModifierGroupKind kind, IEnumerable<ModifierVariantLimit>? variantLimits)
    {
        var limits = (variantLimits ?? []).GroupBy(l => l.VariantId).Select(g => g.Last()).ToList();
        var ceiling = kind == ModifierGroupKind.PizzaFlavors ? MaxPizzaFlavors : int.MaxValue;
        if (Max > ceiling || limits.Any(l => l.Max < Math.Max(1, Min) || l.Max > ceiling))
        {
            return CatalogErrors.InvalidModifierGroup;
        }

        Kind = kind;
        _sizeLimits = limits;
        return Result.Success();
    }

    public static Result<ModifierGroup> Create(Guid tenantId, string name, int min, int max, bool allowRepeat, ModifierPricing pricing, IEnumerable<Modifier> options)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return CatalogErrors.InvalidName;
        }

        var group = new ModifierGroup(tenantId, name.Trim());
        var result = group.Update(name, min, max, allowRepeat, pricing, options);
        return result.IsFailure ? result.Error : group;
    }

    public Result Update(string name, int min, int max, bool allowRepeat, ModifierPricing pricing, IEnumerable<Modifier> options)
    {
        var list = options.Select(o => o with { Id = o.Id == Guid.Empty ? Ids.New() : o.Id, Name = o.Name.Trim() }).ToList();
        if (min < 0 || max < 1 || min > max || list.Count == 0 || list.Any(o => o.Price < 0 || string.IsNullOrWhiteSpace(o.Name) || (o.VariantPrices ?? []).Any(v => v.Price < 0)))
        {
            return CatalogErrors.InvalidModifierGroup;
        }

        Name = name.Trim();
        Min = min;
        Max = max;
        AllowRepeat = allowRepeat;
        Pricing = pricing;
        _options = list;
        return Result.Success();
    }

    /// <summary>
    /// CA-FOOD-02: valida a escolha (mín/máx, repetição, disponibilidade) e calcula o acréscimo de preço
    /// conforme a regra do grupo (CA-FOOD-01: pizza meio a meio pelo maior).
    /// </summary>
    public Result<decimal> Price(IReadOnlyList<(Guid OptionId, int Quantity)> selection, Guid? variantId = null)
    {
        var total = selection.Sum(s => s.Quantity);
        var max = MaxFor(variantId);
        if (total < Min || total > max || selection.Any(s => s.Quantity < 1) || (!AllowRepeat && selection.Any(s => s.Quantity > 1)))
        {
            return CatalogErrors.InvalidSelection(Name, Min, max);
        }

        var chosen = new List<decimal>();
        foreach (var (optionId, quantity) in selection)
        {
            var option = _options.FirstOrDefault(o => o.Id == optionId);
            if (option is null || !option.Available)
            {
                return CatalogErrors.OptionUnavailable;
            }

            chosen.AddRange(Enumerable.Repeat(option.PriceFor(variantId), quantity));
        }

        if (chosen.Count == 0)
        {
            return 0m;
        }

        return Pricing switch
        {
            ModifierPricing.Highest => chosen.Max(),
            ModifierPricing.Average => decimal.Round(chosen.Average(), 2, MidpointRounding.AwayFromZero),
            _ => chosen.Sum(),
        };
    }
}

public static class CatalogErrors
{
    public static readonly Error InvalidName = Error.Validation("catalog.invalid_name", "Informe o nome.");
    public static readonly Error NegativePrice = Error.Validation("catalog.negative_price", "O preço não pode ser negativo.");
    public static readonly Error PricePrecision = Error.Validation("catalog.price_precision", "Use no máximo 4 casas decimais no preço.");
    public static readonly Error InvalidUnit = Error.Validation("catalog.invalid_unit", "Unidade de medida inválida.");
    public static readonly Error InvalidNcm = Error.Validation("catalog.invalid_ncm", "NCM deve ter 8 dígitos.");
    public static readonly Error InvalidCest = Error.Validation("catalog.invalid_cest", "CEST deve ter 7 dígitos.");
    public static readonly Error InvalidCfop = Error.Validation("catalog.invalid_cfop", "CFOP inválido.");
    public static readonly Error InvalidOrigin = Error.Validation("catalog.invalid_origin", "Origem da mercadoria deve ser de 0 a 8.");
    public static readonly Error InvalidBarcode = Error.Validation("catalog.invalid_barcode", "Código de barras inválido.");
    public static readonly Error InvalidChannel = Error.Validation("catalog.invalid_channel", "Canal de venda inválido.");
    public static readonly Error NotAService = Error.Validation("catalog.not_a_service", "Somente serviços têm configuração de agenda.");
    public static readonly Error InvalidDuration = Error.Validation("catalog.invalid_duration", "Duração deve ser de 5 a 1440 minutos.");
    public static readonly Error NotAKit = Error.Validation("catalog.not_a_kit", "Somente kits têm componentes.");
    public static readonly Error InvalidKit = Error.Validation("catalog.invalid_kit", "Componentes do kit inválidos.");
    public static readonly Error NoVariantsForType = Error.Validation("catalog.no_variants", "Kits não têm grade de variações.");
    public static readonly Error InvalidGrid = Error.Validation("catalog.invalid_grid", "Informe atributos e valores para gerar a grade.");
    public static readonly Error GridTooLarge = Error.Validation("catalog.grid_too_large", "A grade passaria de 200 variações.");
    public static readonly Error VariantNotFound = Error.NotFound("catalog.variant_not_found", "Variação não encontrada.");
    public static readonly Error NotFound = Error.NotFound("catalog.not_found", "Item não encontrado.");
    public static readonly Error SkuDuplicated = Error.Conflict("catalog.item.sku_duplicated", "Já existe um item com este SKU.");
    public static readonly Error BarcodeDuplicated = Error.Conflict("catalog.item.barcode_duplicated", "Este código de barras já está em outro item.");
    public static readonly Error CategoryCycle = Error.Validation("catalog.category_cycle", "Uma categoria não pode ser filha dela mesma.");
    public static readonly Error InvalidModifierGroup = Error.Validation("catalog.invalid_modifier_group", "Grupo de complementos inválido: confira mínimo, máximo e opções.");
    public static readonly Error OptionUnavailable = Error.Validation("catalog.option_unavailable", "Opção indisponível.");

    public static Error InvalidSelection(string group, int min, int max) =>
        Error.Validation("catalog.invalid_selection", min == max ? $"{group}: escolha {min}." : $"{group}: escolha de {min} a {max}.");
}
