using Mawi.SharedKernel.Domain;
using Mawi.SharedKernel.Results;
using Mawi.SharedKernel.ValueObjects;

namespace Mawi.Modules.Customers.Domain;

public enum PersonType
{
    Individual = 0,
    Company = 1,
}

public enum CustomerStatus
{
    Active = 0,
    Inactive = 1,
    Merged = 2,
    Anonymized = 3,
}

public sealed record CustomerAddress(Guid Id, string Label, Address Address, bool IsDefault);

/// <summary>Registro de consentimento (finalidade, canal, texto aceito, data; revogação).</summary>
public sealed record Consent(string Purpose, bool Granted, DateTimeOffset At, string Channel, string? Text);

/// <summary>
/// Cliente do negócio (docs/20 §20.6). Cadastro rápido exige só o nome (PDV) ou nome + celular (RN-CUS-01).
/// </summary>
public sealed class Customer : AggregateRoot<Guid>
{
    private List<CustomerAddress> _addresses = [];
    private List<string> _tags = [];
    private List<Consent> _consents = [];
    private List<CustomerAsset> _assets = [];
    private Dictionary<string, string> _customFields = [];

    private Customer()
    {
    }

    private Customer(Guid tenantId, PersonType type, string name)
        : base(Ids.New(), tenantId)
    {
        Type = type;
        Name = name;
        Status = CustomerStatus.Active;
    }

    public PersonType Type { get; private set; }

    public string Name { get; private set; } = string.Empty;

    /// <summary>Apelido ou nome fantasia.</summary>
    public string? Nickname { get; private set; }

    /// <summary>CPF ou CNPJ só com dígitos/letras.</summary>
    public string? Document { get; private set; }

    public string? StateRegistration { get; private set; }

    public DateOnly? BirthDate { get; private set; }

    /// <summary>Celular principal (DDI 55 + DDD + número) — também WhatsApp.</summary>
    public string? Phone { get; private set; }

    public string? SecondaryPhone { get; private set; }

    public string? Email { get; private set; }

    public string? Notes { get; private set; }

    public decimal? CreditLimit { get; private set; }

    public Guid? PriceListId { get; private set; }

    public string? Origin { get; private set; }

    public CustomerStatus Status { get; private set; }

    /// <summary>Quando mesclado, aponta para o cadastro que ficou.</summary>
    public Guid? MergedIntoId { get; private set; }

    public IReadOnlyList<CustomerAddress> Addresses => _addresses;

    public IReadOnlyList<string> Tags => _tags;

    public IReadOnlyList<Consent> Consents => _consents;

    public IReadOnlyList<CustomerAsset> Assets => _assets;

    public IReadOnlyDictionary<string, string> CustomFields => _customFields;

    public static Result<Customer> Create(Guid tenantId, PersonType type, string name) =>
        string.IsNullOrWhiteSpace(name) || name.Trim().Length > 160
            ? CustomerErrors.InvalidName
            : new Customer(tenantId, type, name.Trim());

    public Result UpdateProfile(
        PersonType type,
        string name,
        string? nickname,
        string? document,
        string? stateRegistration,
        DateOnly? birthDate,
        string? phone,
        string? secondaryPhone,
        string? email,
        string? notes,
        string? origin)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 160)
        {
            return CustomerErrors.InvalidName;
        }

        string? doc = null;
        if (!string.IsNullOrWhiteSpace(document))
        {
            if (type == PersonType.Individual)
            {
                var cpf = Cpf.Create(document);
                if (cpf.IsFailure)
                {
                    return cpf.Error;
                }

                doc = cpf.Value.Value;
            }
            else
            {
                var cnpj = Cnpj.Create(document);
                if (cnpj.IsFailure)
                {
                    return cnpj.Error;
                }

                doc = cnpj.Value.Value;
            }
        }

        var mainPhone = ParsePhone(phone);
        if (mainPhone.IsFailure)
        {
            return mainPhone.Error;
        }

        var otherPhone = ParsePhone(secondaryPhone);
        if (otherPhone.IsFailure)
        {
            return otherPhone.Error;
        }

        string? mail = null;
        if (!string.IsNullOrWhiteSpace(email))
        {
            var parsed = Mawi.SharedKernel.ValueObjects.Email.Create(email);
            if (parsed.IsFailure)
            {
                return parsed.Error;
            }

            mail = parsed.Value.Value;
        }

        Type = type;
        Name = name.Trim();
        Nickname = Blank(nickname);
        Document = doc;
        StateRegistration = Blank(stateRegistration);
        BirthDate = birthDate;
        Phone = mainPhone.Value;
        SecondaryPhone = otherPhone.Value;
        Email = mail;
        Notes = Blank(notes);
        Origin = Blank(origin);
        return Result.Success();
    }

    public Result SetCommercial(decimal? creditLimit, Guid? priceListId)
    {
        if (creditLimit < 0)
        {
            return CustomerErrors.InvalidCreditLimit;
        }

        CreditLimit = creditLimit;
        PriceListId = priceListId;
        return Result.Success();
    }

    public void SetTags(IEnumerable<string> tags) =>
        _tags = tags.Select(t => t.Trim().ToLowerInvariant()).Where(t => t.Length is > 0 and <= 40).Distinct().Take(30).ToList();

    public void SetCustomFields(IReadOnlyDictionary<string, string> values) =>
        _customFields = values.Where(kv => !string.IsNullOrWhiteSpace(kv.Value)).ToDictionary(kv => kv.Key, kv => kv.Value.Trim());

    public CustomerAddress AddAddress(string label, Address address, bool isDefault)
    {
        if (isDefault || _addresses.Count == 0)
        {
            _addresses = _addresses.Select(a => a with { IsDefault = false }).ToList();
            isDefault = true;
        }

        var added = new CustomerAddress(Ids.New(), string.IsNullOrWhiteSpace(label) ? "Principal" : label.Trim(), address, isDefault);
        _addresses.Add(added);
        return added;
    }

    public Result RemoveAddress(Guid addressId)
    {
        var address = _addresses.FirstOrDefault(a => a.Id == addressId);
        if (address is null)
        {
            return CustomerErrors.AddressNotFound;
        }

        _addresses.Remove(address);
        if (address.IsDefault && _addresses.Count > 0)
        {
            _addresses[0] = _addresses[0] with { IsDefault = true };
        }

        return Result.Success();
    }

    /// <summary>Registra consentimento ou revogação (histórico preservado).</summary>
    public void RecordConsent(string purpose, bool granted, DateTimeOffset at, string channel, string? text)
    {
        _consents.Add(new Consent(purpose, granted, at, channel, text));
        Raise(new CustomerConsentChanged(Id, purpose, granted));
    }

    /// <summary>RN-CUS-04: vale o último registro da finalidade.</summary>
    public bool HasConsent(string purpose) =>
        _consents.Where(c => c.Purpose == purpose).OrderBy(c => c.At).LastOrDefault()?.Granted == true;

    public Result<CustomerAsset> AddAsset(string assetType, string name, IReadOnlyDictionary<string, string> fields)
    {
        if (string.IsNullOrWhiteSpace(assetType) || string.IsNullOrWhiteSpace(name))
        {
            return CustomerErrors.InvalidAsset;
        }

        var asset = CustomerAsset.Create(assetType, name, fields);
        _assets.Add(asset);
        return asset;
    }

    public Result UpdateAsset(Guid assetId, string name, IReadOnlyDictionary<string, string> fields, bool active)
    {
        var asset = _assets.FirstOrDefault(a => a.Id == assetId);
        if (asset is null)
        {
            return CustomerErrors.AssetNotFound;
        }

        asset.Update(name, fields, active);
        return Result.Success();
    }

    /// <summary>
    /// RN-CUS-02: absorve o cadastro duplicado. Endereços, tags, ativos e consentimentos são unidos;
    /// dados em branco aqui são preenchidos com os do duplicado. O duplicado fica marcado como mesclado.
    /// </summary>
    public Result MergeFrom(Customer duplicate)
    {
        if (duplicate.Id == Id || duplicate.TenantId != TenantId)
        {
            return CustomerErrors.InvalidMerge;
        }

        if (duplicate.Status is CustomerStatus.Merged or CustomerStatus.Anonymized)
        {
            return CustomerErrors.InvalidMerge;
        }

        Document ??= duplicate.Document;
        Phone ??= duplicate.Phone;
        SecondaryPhone ??= duplicate.SecondaryPhone ?? (duplicate.Phone != Phone ? duplicate.Phone : null);
        Email ??= duplicate.Email;
        BirthDate ??= duplicate.BirthDate;
        Nickname ??= duplicate.Nickname;
        Notes = string.Join("\n", new[] { Notes, duplicate.Notes }.Where(n => !string.IsNullOrWhiteSpace(n)));
        Notes = Notes.Length == 0 ? null : Notes;
        CreditLimit ??= duplicate.CreditLimit;

        foreach (var address in duplicate._addresses.Where(a => _addresses.All(x => x.Address != a.Address)))
        {
            _addresses.Add(address with { Id = Ids.New(), IsDefault = _addresses.Count == 0 });
        }

        _tags = _tags.Union(duplicate._tags).ToList();
        _consents.AddRange(duplicate._consents);
        _consents = _consents.OrderBy(c => c.At).ToList();
        foreach (var asset in duplicate._assets)
        {
            _assets.Add(asset.CopyForMerge());
        }

        foreach (var (key, value) in duplicate._customFields)
        {
            _customFields.TryAdd(key, value);
        }

        duplicate.Status = CustomerStatus.Merged;
        duplicate.MergedIntoId = Id;
        Raise(new CustomersMerged(Id, duplicate.Id));
        return Result.Success();
    }

    /// <summary>
    /// RN-CUS-05: anonimização a pedido do titular. Remove dados pessoais; mantém o registro
    /// para não quebrar vendas e documentos fiscais que a lei exige guardar.
    /// </summary>
    public void Anonymize(DateTimeOffset at)
    {
        Name = $"Cliente anonimizado {Id.ToString()[..8]}";
        Nickname = null;
        Document = null;
        StateRegistration = null;
        BirthDate = null;
        Phone = null;
        SecondaryPhone = null;
        Email = null;
        Notes = null;
        _addresses = [];
        _tags = [];
        _assets = [];
        _customFields = [];
        _consents = [new Consent("anonymized", false, at, "titular", "Dados anonimizados a pedido do titular (LGPD art. 18).")];
        Status = CustomerStatus.Anonymized;
    }

    public void Deactivate() => Status = Status == CustomerStatus.Active ? CustomerStatus.Inactive : Status;

    public void Activate() => Status = Status == CustomerStatus.Inactive ? CustomerStatus.Active : Status;

    private static Result<string?> ParsePhone(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return Result.Success<string?>(null);
        }

        var parsed = Mawi.SharedKernel.ValueObjects.Phone.Create(input);
        return parsed.IsFailure ? parsed.Error : Result.Success<string?>(parsed.Value.Value);
    }

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

/// <summary>
/// Ativo do cliente (docs/01 §5): veículo, aparelho, pet, imóvel, equipamento.
/// Os campos seguem o tipo de ativo configurado no módulo Organização.
/// </summary>
public sealed class CustomerAsset : Entity<Guid>
{
    private Dictionary<string, string> _fields = [];

    private CustomerAsset()
    {
    }

    private CustomerAsset(string assetType, string name, IReadOnlyDictionary<string, string> fields)
        : base(Ids.New())
    {
        AssetType = assetType;
        Name = name.Trim();
        _fields = Clean(fields);
        IsActive = true;
    }

    public string AssetType { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public bool IsActive { get; private set; }

    public IReadOnlyDictionary<string, string> Fields => _fields;

    /// <summary>Chave de busca (placa, IMEI/série, nome do pet) normalizada.</summary>
    public string SearchKey => string.Join(' ', new[] { Name }.Concat(_fields.Where(f => f.Key is "plate" or "serial" or "vin" or "name" or "frame" or "imei").Select(f => f.Value)))
        .ToUpperInvariant();

    internal static CustomerAsset Create(string assetType, string name, IReadOnlyDictionary<string, string> fields) => new(assetType, name, fields);

    internal void Update(string name, IReadOnlyDictionary<string, string> fields, bool active)
    {
        if (!string.IsNullOrWhiteSpace(name))
        {
            Name = name.Trim();
        }

        _fields = Clean(fields);
        IsActive = active;
    }

    internal CustomerAsset CopyForMerge() => new(AssetType, Name, _fields) { IsActive = IsActive };

    private static Dictionary<string, string> Clean(IReadOnlyDictionary<string, string> fields) =>
        fields.Where(kv => !string.IsNullOrWhiteSpace(kv.Value))
            .ToDictionary(kv => kv.Key, kv => kv.Key == "plate" ? NormalizePlate(kv.Value) : kv.Value.Trim());

    /// <summary>Placa no padrão Mercosul ou antigo, sem hífen: "abc-1d23" → "ABC1D23".</summary>
    public static string NormalizePlate(string plate) => new(plate.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
}

public sealed record CustomerConsentChanged(Guid CustomerId, string Purpose, bool Granted) : DomainEvent;

public sealed record CustomersMerged(Guid KeptId, Guid RemovedId) : DomainEvent;

public static class CustomerErrors
{
    public static readonly Error InvalidName = Error.Validation("customers.invalid_name", "Informe o nome (até 160 caracteres).");
    public static readonly Error InvalidCreditLimit = Error.Validation("customers.invalid_credit_limit", "Limite de crédito não pode ser negativo.");
    public static readonly Error InvalidAsset = Error.Validation("customers.invalid_asset", "Informe o tipo e o nome do item do cliente.");
    public static readonly Error AssetNotFound = Error.NotFound("customers.asset_not_found", "Item do cliente não encontrado.");
    public static readonly Error AddressNotFound = Error.NotFound("customers.address_not_found", "Endereço não encontrado.");
    public static readonly Error NotFound = Error.NotFound("customers.not_found", "Cliente não encontrado.");
    public static readonly Error InvalidMerge = Error.Validation("customers.invalid_merge", "Não é possível mesclar estes cadastros.");
    public static readonly Error DocumentDuplicated = Error.Conflict("customers.document_duplicated", "Já existe um cliente com este CPF/CNPJ.");
    public static readonly Error UnknownConsentPurpose = Error.Validation("customers.unknown_consent", "Finalidade de consentimento desconhecida.");
}
