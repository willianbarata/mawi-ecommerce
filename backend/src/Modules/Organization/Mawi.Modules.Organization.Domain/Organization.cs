using System.Text.RegularExpressions;
using Mawi.SharedKernel.Domain;
using Mawi.SharedKernel.Results;
using Mawi.SharedKernel.ValueObjects;

namespace Mawi.Modules.Organization.Domain;

public readonly record struct EstablishmentId(Guid Value)
{
    public static EstablishmentId New() => new(Ids.New());

    public override string ToString() => Value.ToString();
}

public enum TaxRegime
{
    SimplesNacional = 0,
    Mei = 1,
    LucroPresumido = 2,
    LucroReal = 3,
}

/// <summary>Faixa de funcionamento em um dia da semana (horário local da unidade). Close &lt; Open = vira a meia-noite.</summary>
public sealed record OpeningRange(DayOfWeek Day, TimeOnly Open, TimeOnly Close);

/// <summary>Exceção de calendário: feriado fechado ou horário especial.</summary>
public sealed record CalendarException(DateOnly Date, bool Closed, TimeOnly? Open, TimeOnly? Close, string? Description);

/// <summary>Unidade/loja/filial (docs/20 §20.3), com CNPJ, endereço e horários próprios.</summary>
public sealed class Establishment : AggregateRoot<EstablishmentId>
{
    private List<OpeningRange> _openingHours = [];
    private List<CalendarException> _exceptions = [];

    private Establishment()
    {
    }

    private Establishment(EstablishmentId id, Guid tenantId, string name, bool isHeadquarters)
        : base(id, tenantId)
    {
        Name = name;
        IsHeadquarters = isHeadquarters;
        IsActive = true;
        TimeZone = "America/Sao_Paulo";
        TaxRegime = TaxRegime.SimplesNacional;
    }

    public string Name { get; private set; } = string.Empty;

    public string? Document { get; private set; }

    public string? StateRegistration { get; private set; }

    public string? MunicipalRegistration { get; private set; }

    public TaxRegime TaxRegime { get; private set; }

    public Address? Address { get; private set; }

    public string? Phone { get; private set; }

    public string? Email { get; private set; }

    public string TimeZone { get; private set; } = string.Empty;

    public bool IsHeadquarters { get; private set; }

    public bool IsActive { get; private set; }

    /// <summary>RN-ORG-02: "Pausar recebimento" sobrepõe o horário (ex.: cozinha lotada).</summary>
    public bool IsPaused { get; private set; }

    public IReadOnlyList<OpeningRange> OpeningHours => _openingHours;

    public IReadOnlyList<CalendarException> Exceptions => _exceptions;

    public static Result<Establishment> Create(Guid tenantId, string name, bool isHeadquarters = false)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 120)
        {
            return OrganizationErrors.InvalidName;
        }

        var establishment = new Establishment(EstablishmentId.New(), tenantId, name.Trim(), isHeadquarters);
        establishment.SetDefaultHours();
        return establishment;
    }

    public Result UpdateDetails(
        string name,
        string? document,
        string? stateRegistration,
        string? municipalRegistration,
        TaxRegime regime,
        Address? address,
        string? phone,
        string? email)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 120)
        {
            return OrganizationErrors.InvalidName;
        }

        string? normalizedDocument = null;
        if (!string.IsNullOrWhiteSpace(document))
        {
            normalizedDocument = Cnpj.IsValid(document) ? Cnpj.Create(document).Value.Value
                : Cpf.IsValid(document) ? Cpf.Create(document).Value.Value
                : null;
            if (normalizedDocument is null)
            {
                return OrganizationErrors.InvalidDocument;
            }
        }

        string? normalizedPhone = null;
        if (!string.IsNullOrWhiteSpace(phone))
        {
            var parsed = Mawi.SharedKernel.ValueObjects.Phone.Create(phone);
            if (parsed.IsFailure)
            {
                return parsed.Error;
            }

            normalizedPhone = parsed.Value.Value;
        }

        string? normalizedEmail = null;
        if (!string.IsNullOrWhiteSpace(email))
        {
            var parsed = Mawi.SharedKernel.ValueObjects.Email.Create(email);
            if (parsed.IsFailure)
            {
                return parsed.Error;
            }

            normalizedEmail = parsed.Value.Value;
        }

        Name = name.Trim();
        Document = normalizedDocument;
        StateRegistration = string.IsNullOrWhiteSpace(stateRegistration) ? null : stateRegistration.Trim();
        MunicipalRegistration = string.IsNullOrWhiteSpace(municipalRegistration) ? null : municipalRegistration.Trim();
        TaxRegime = regime;
        Address = address;
        Phone = normalizedPhone;
        Email = normalizedEmail;
        return Result.Success();
    }

    public Result SetOpeningHours(IEnumerable<OpeningRange> ranges, IEnumerable<CalendarException> exceptions)
    {
        var list = ranges.ToList();
        if (list.Any(r => r.Open == r.Close))
        {
            return OrganizationErrors.InvalidHours;
        }

        _openingHours = list.OrderBy(r => r.Day).ThenBy(r => r.Open).ToList();
        _exceptions = exceptions.OrderBy(e => e.Date).ToList();
        return Result.Success();
    }

    public void Pause() => IsPaused = true;

    public void Resume() => IsPaused = false;

    public void Deactivate() => IsActive = false;

    public void Activate() => IsActive = true;

    /// <summary>Aberto agora? Considera fuso da unidade, exceções do dia, faixas que viram a meia-noite e pausa.</summary>
    public bool IsOpenAt(DateTimeOffset instant)
    {
        if (!IsActive || IsPaused)
        {
            return false;
        }

        var zone = TimeZoneInfo.FindSystemTimeZoneById(TimeZone);
        var local = TimeZoneInfo.ConvertTime(instant, zone);
        var date = DateOnly.FromDateTime(local.DateTime);
        var time = TimeOnly.FromDateTime(local.DateTime);

        var exception = _exceptions.FirstOrDefault(e => e.Date == date);
        if (exception is not null)
        {
            return !exception.Closed && exception.Open is { } o && exception.Close is { } c && InRange(time, o, c);
        }

        // Faixa de hoje, ou faixa de ontem que atravessou a meia-noite (ex.: 18:00–02:00).
        var yesterday = local.DayOfWeek == DayOfWeek.Sunday ? DayOfWeek.Saturday : local.DayOfWeek - 1;
        return _openingHours.Any(r => r.Day == local.DayOfWeek && (r.Close > r.Open ? time >= r.Open && time < r.Close : time >= r.Open))
            || _openingHours.Any(r => r.Day == yesterday && r.Close < r.Open && time < r.Close);
    }

    private static bool InRange(TimeOnly time, TimeOnly open, TimeOnly close) =>
        close > open ? time >= open && time < close : time >= open || time < close;

    private void SetDefaultHours()
    {
        // Seg–Sáb 08:00–18:00 como ponto de partida (o assistente de onboarding ajusta).
        _openingHours = Enum.GetValues<DayOfWeek>()
            .Where(d => d != DayOfWeek.Sunday)
            .Select(d => new OpeningRange(d, new TimeOnly(8, 0), new TimeOnly(18, 0)))
            .ToList();
    }
}

/// <summary>Aparência (white label) e terminologia do tenant — um registro por tenant.</summary>
public sealed partial class OrganizationSettings : AggregateRoot<Guid>
{
    public static readonly string[] Fonts = ["Inter", "Poppins", "Nunito", "Montserrat", "Roboto"];
    public static readonly int[] Radii = [0, 8, 16];

    private Dictionary<string, string> _terminology = [];

    private OrganizationSettings()
    {
    }

    private OrganizationSettings(Guid tenantId)
        : base(Ids.New(), tenantId)
    {
        PrimaryColor = "#3949ab";
        SecondaryColor = "#00897b";
        FontFamily = "Inter";
        Radius = 8;
    }

    public string? LogoUrl { get; private set; }

    public string PrimaryColor { get; private set; } = string.Empty;

    public string SecondaryColor { get; private set; } = string.Empty;

    public string FontFamily { get; private set; } = string.Empty;

    public int Radius { get; private set; }

    public IReadOnlyDictionary<string, string> Terminology => _terminology;

    public static OrganizationSettings CreateDefault(Guid tenantId) => new(tenantId);

    public Result UpdateAppearance(string? logoUrl, string primary, string secondary, string font, int radius)
    {
        if (!ColorRegex().IsMatch(primary) || !ColorRegex().IsMatch(secondary))
        {
            return OrganizationErrors.InvalidColor;
        }

        if (!Fonts.Contains(font) || !Radii.Contains(radius))
        {
            return OrganizationErrors.InvalidAppearance;
        }

        LogoUrl = string.IsNullOrWhiteSpace(logoUrl) ? null : logoUrl.Trim();
        PrimaryColor = primary.ToLowerInvariant();
        SecondaryColor = secondary.ToLowerInvariant();
        FontFamily = font;
        Radius = radius;
        return Result.Success();
    }

    /// <summary>Sobrescritas de termos ("customer" → "Tutor"). Chaves desconhecidas são rejeitadas.</summary>
    public Result SetTerminology(IReadOnlyDictionary<string, string> overrides)
    {
        string[] allowed = ["customer", "customers", "asset", "assets", "professional", "professionals", "appointment", "appointments", "serviceOrder", "serviceOrders", "product", "products"];
        if (overrides.Keys.Any(k => !allowed.Contains(k)) || overrides.Values.Any(v => string.IsNullOrWhiteSpace(v) || v.Length > 40))
        {
            return OrganizationErrors.InvalidTerminology;
        }

        _terminology = overrides.ToDictionary(k => k.Key, v => v.Value.Trim());
        return Result.Success();
    }

    [GeneratedRegex("^#[0-9a-fA-F]{6}$", RegexOptions.CultureInvariant)]
    private static partial Regex ColorRegex();
}

public enum CustomFieldType
{
    Text = 0,
    Number = 1,
    Date = 2,
    Select = 3,
    Boolean = 4,
    File = 5,
}

/// <summary>Definição de campo personalizado (RN-ORG-03: desativar não apaga dados).</summary>
public sealed partial class CustomFieldDefinition : AggregateRoot<Guid>
{
    private List<string> _options = [];

    private CustomFieldDefinition()
    {
    }

    private CustomFieldDefinition(Guid tenantId, string target, string key, string label, CustomFieldType type)
        : base(Ids.New(), tenantId)
    {
        Target = target;
        Key = key;
        Label = label;
        Type = type;
        IsActive = true;
    }

    public string Target { get; private set; } = string.Empty;

    public string Key { get; private set; } = string.Empty;

    public string Label { get; private set; } = string.Empty;

    public CustomFieldType Type { get; private set; }

    public IReadOnlyList<string> Options => _options;

    public bool Required { get; private set; }

    public bool VisibleToPublic { get; private set; }

    public int Order { get; private set; }

    public bool IsActive { get; private set; }

    public static Result<CustomFieldDefinition> Create(Guid tenantId, string target, string key, string label, CustomFieldType type)
    {
        if (!Contracts.CustomFieldTargets.All.Contains(target))
        {
            return OrganizationErrors.InvalidTarget;
        }

        if (!KeyRegex().IsMatch(key))
        {
            return OrganizationErrors.InvalidFieldKey;
        }

        var field = new CustomFieldDefinition(tenantId, target, key, label.Trim(), type);
        return field.Validate();
    }

    public Result<CustomFieldDefinition> Update(string label, IEnumerable<string> options, bool required, bool visibleToPublic, int order)
    {
        Label = label.Trim();
        _options = options.Select(o => o.Trim()).Where(o => o.Length > 0).Distinct().ToList();
        Required = required;
        VisibleToPublic = visibleToPublic;
        Order = order;
        return Validate();
    }

    public void Deactivate() => IsActive = false;

    public void Activate() => IsActive = true;

    private Result<CustomFieldDefinition> Validate()
    {
        if (string.IsNullOrWhiteSpace(Label) || Label.Length > 60)
        {
            return OrganizationErrors.InvalidName;
        }

        return this;
    }

    [GeneratedRegex("^[a-z][a-z0-9_]{1,39}$", RegexOptions.CultureInvariant)]
    private static partial Regex KeyRegex();
}

/// <summary>Campo de um tipo de ativo do cliente (docs/01 §5).</summary>
public sealed record AssetFieldDefinition(string Key, string Label, CustomFieldType Type, bool Required, string[]? Options = null, bool Sensitive = false);

/// <summary>Tipo de ativo do cliente: veículo, aparelho, pet, imóvel, equipamento...</summary>
public sealed class AssetType : AggregateRoot<Guid>
{
    private List<AssetFieldDefinition> _fields = [];

    private AssetType()
    {
    }

    private AssetType(Guid tenantId, string code, string name, IEnumerable<AssetFieldDefinition> fields)
        : base(Ids.New(), tenantId)
    {
        Code = code;
        Name = name;
        _fields = fields.ToList();
        IsActive = true;
    }

    public string Code { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public IReadOnlyList<AssetFieldDefinition> Fields => _fields;

    public bool IsActive { get; private set; }

    public static AssetType Create(Guid tenantId, string code, string name, IEnumerable<AssetFieldDefinition> fields) => new(tenantId, code, name, fields);

    public void Update(string name, IEnumerable<AssetFieldDefinition> fields)
    {
        Name = name.Trim();
        _fields = fields.ToList();
    }
}

/// <summary>Presets de tipos de ativo (docs/01 §5).</summary>
public static class AssetTypePresets
{
    private static AssetFieldDefinition T(string key, string label, bool required = false, bool sensitive = false) => new(key, label, CustomFieldType.Text, required, null, sensitive);

    private static AssetFieldDefinition N(string key, string label) => new(key, label, CustomFieldType.Number, false);

    private static AssetFieldDefinition D(string key, string label) => new(key, label, CustomFieldType.Date, false);

    private static AssetFieldDefinition S(string key, string label, params string[] options) => new(key, label, CustomFieldType.Select, false, options);

    public static IReadOnlyDictionary<string, (string Name, AssetFieldDefinition[] Fields)> All { get; } = new Dictionary<string, (string, AssetFieldDefinition[])>
    {
        ["vehicle"] = ("Veículo", [T("plate", "Placa", true), T("make", "Marca"), T("model", "Modelo"), N("year", "Ano"), T("color", "Cor"), T("vin", "Chassi"), N("odometer", "Km atual"), S("fuel", "Combustível", "Gasolina", "Etanol", "Flex", "Diesel", "GNV", "Elétrico")]),
        ["motorcycle"] = ("Moto/Bicicleta", [T("plate", "Placa"), T("make", "Marca"), T("model", "Modelo"), N("year", "Ano"), T("color", "Cor"), T("frame", "Chassi/Quadro")]),
        ["device"] = ("Aparelho", [S("kind", "Tipo", "Celular", "Notebook", "Computador", "Tablet", "Videogame", "Eletrodoméstico", "Outro"), T("make", "Marca"), T("model", "Modelo"), T("serial", "IMEI/Série"), T("color", "Cor"), T("unlock", "Senha/Padrão", sensitive: true), T("accessories", "Acessórios deixados")]),
        ["pet"] = ("Pet", [T("name", "Nome", true), S("species", "Espécie", "Cão", "Gato", "Ave", "Outro"), T("breed", "Raça"), S("size", "Porte", "P", "M", "G", "GG"), S("sex", "Sexo", "Macho", "Fêmea"), D("birth", "Nascimento"), N("weight", "Peso (kg)"), T("allergies", "Alergias")]),
        ["property"] = ("Imóvel/Local", [T("address", "Endereço", true), S("kind", "Tipo", "Casa", "Apartamento", "Comércio", "Galpão", "Outro"), N("area", "Área (m²)"), T("access", "Observações de acesso")]),
        ["equipment"] = ("Equipamento", [T("kind", "Tipo", true), T("make", "Marca"), T("model", "Modelo"), T("serial", "Série"), T("capacity", "Capacidade (BTUs, kWp...)"), D("installedAt", "Instalação"), T("location", "Local")]),
        ["dependent"] = ("Dependente", [T("name", "Nome", true), D("birth", "Nascimento"), T("relationship", "Parentesco")]),
        ["generic"] = ("Item", [T("name", "Nome", true), T("description", "Descrição")]),
    };

    /// <summary>Tipos de ativo criados por perfil de negócio.</summary>
    public static IReadOnlyList<string> ForProfile(string profileCode) => profileCode switch
    {
        "auto_parts" => ["vehicle"],
        "repair_shop" => ["vehicle", "motorcycle", "device", "generic"],
        "field_service" => ["equipment", "property"],
        "beauty_wellness" => ["pet"],
        "health" => ["pet", "dependent"],
        "education" => ["dependent"],
        "rental_booking" => ["generic"],
        "retail" => ["pet"],
        _ => [],
    };
}

public static class OrganizationErrors
{
    public static readonly Error InvalidName = Error.Validation("org.invalid_name", "Informe o nome (até 120 caracteres).");
    public static readonly Error InvalidDocument = Error.Validation("org.invalid_document", "CPF ou CNPJ inválido.");
    public static readonly Error InvalidHours = Error.Validation("org.invalid_hours", "Horário de abertura e fechamento não podem ser iguais.");
    public static readonly Error InvalidColor = Error.Validation("org.invalid_color", "Cor inválida. Use o formato #RRGGBB.");
    public static readonly Error InvalidAppearance = Error.Validation("org.invalid_appearance", "Fonte ou arredondamento não suportado.");
    public static readonly Error InvalidTerminology = Error.Validation("org.invalid_terminology", "Termo desconhecido ou vazio.");
    public static readonly Error InvalidTarget = Error.Validation("org.custom_field.invalid_target", "Entidade não aceita campos personalizados.");
    public static readonly Error InvalidFieldKey = Error.Validation("org.custom_field.invalid_key", "Chave inválida: use letras minúsculas, números e _ (ex.: grau_od).");
    public static readonly Error FieldKeyTaken = Error.Conflict("org.custom_field.key_taken", "Já existe um campo com esta chave.");
    public static readonly Error NotFound = Error.NotFound("org.not_found", "Registro não encontrado.");
    public static readonly Error LastActiveEstablishment = Error.Conflict("org.establishment.last_active", "A empresa precisa de pelo menos uma unidade ativa.");
}
