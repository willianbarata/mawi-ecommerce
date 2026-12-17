using Mawi.Application.Abstractions;
using Mawi.Application.Events;
using Mawi.Application.Messaging;
using Mawi.Modules.Audit.Contracts;
using Mawi.Modules.Organization.Contracts;
using Mawi.Modules.Organization.Domain;
using Mawi.Modules.Platform.Contracts;
using Mawi.SharedKernel.Results;
using Mawi.SharedKernel.ValueObjects;

namespace Mawi.Modules.Organization.Application;

// ---------- Portas ----------

public interface IOrganizationRepository
{
    Task<OrganizationSettings?> GetSettingsAsync(CancellationToken cancellationToken);

    void AddSettings(OrganizationSettings settings);

    Task<IReadOnlyList<Establishment>> GetEstablishmentsAsync(CancellationToken cancellationToken);

    Task<Establishment?> GetEstablishmentAsync(EstablishmentId id, CancellationToken cancellationToken);

    void AddEstablishment(Establishment establishment);

    Task<IReadOnlyList<CustomFieldDefinition>> GetCustomFieldsAsync(string? target, CancellationToken cancellationToken);

    Task<CustomFieldDefinition?> GetCustomFieldAsync(Guid id, CancellationToken cancellationToken);

    void AddCustomField(CustomFieldDefinition field);

    Task<IReadOnlyList<AssetType>> GetAssetTypesAsync(CancellationToken cancellationToken);

    Task<AssetType?> GetAssetTypeAsync(Guid id, CancellationToken cancellationToken);

    void AddAssetType(AssetType type);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

public sealed record CompanyLookup(string Document, string LegalName, string? TradeName, AddressLookupDto? Address, string? Phone, string? Email);

public sealed record AddressLookupDto(string ZipCode, string Street, string District, string City, string State, string? CityIbgeCode);

/// <summary>Consulta de CNPJ e CEP (BrasilAPI com ViaCEP de reserva) — RN F1-BE-12.</summary>
public interface IBrazilLookup
{
    Task<CompanyLookup?> FindCompanyAsync(string cnpj, CancellationToken cancellationToken);

    Task<AddressLookupDto?> FindAddressAsync(string cep, CancellationToken cancellationToken);
}

// ---------- Inicialização do tenant (evento do Platform) ----------

/// <summary>
/// Ao criar um tenant: aparência padrão, unidade matriz com o nome do negócio e tipos de ativo do perfil.
/// Idempotente (o Outbox entrega pelo menos uma vez).
/// </summary>
internal sealed class InitializeOrganizationOnTenantCreated(IOrganizationRepository repository)
    : IIntegrationEventHandler<TenantCreatedIntegrationEvent>
{
    public async Task Handle(TenantCreatedIntegrationEvent e, CancellationToken cancellationToken) =>
        await OrganizationBootstrap.EnsureAsync(repository, e.TenantId, e.Name, e.ProfileCode, cancellationToken);
}

public static class OrganizationBootstrap
{
    public static async Task<OrganizationSettings> EnsureAsync(IOrganizationRepository repository, Guid tenantId, string? businessName, string? profileCode, CancellationToken cancellationToken)
    {
        var settings = await repository.GetSettingsAsync(cancellationToken);
        if (settings is null)
        {
            settings = OrganizationSettings.CreateDefault(tenantId);
            repository.AddSettings(settings);
        }

        if ((await repository.GetEstablishmentsAsync(cancellationToken)).Count == 0)
        {
            repository.AddEstablishment(Establishment.Create(tenantId, businessName ?? "Matriz", isHeadquarters: true).Value);
        }

        if (profileCode is not null)
        {
            var existing = (await repository.GetAssetTypesAsync(cancellationToken)).Select(a => a.Code).ToHashSet();
            foreach (var code in AssetTypePresets.ForProfile(profileCode).Where(c => !existing.Contains(c)))
            {
                var preset = AssetTypePresets.All[code];
                repository.AddAssetType(AssetType.Create(tenantId, code, preset.Name, preset.Fields));
            }
        }

        await repository.SaveChangesAsync(cancellationToken);
        return settings;
    }
}

// ---------- Aparência e terminologia ----------

public sealed record SettingsDto(string? LogoUrl, string PrimaryColor, string SecondaryColor, string FontFamily, int Radius, IReadOnlyDictionary<string, string> Terminology);

public sealed record GetSettingsQuery : IQuery<SettingsDto>;

internal sealed class GetSettingsHandler(ITenantContext tenant, IOrganizationRepository repository) : IQueryHandler<GetSettingsQuery, SettingsDto>
{
    public async Task<Result<SettingsDto>> Handle(GetSettingsQuery request, CancellationToken cancellationToken)
    {
        // Cria os padrões sob demanda caso o evento de criação ainda não tenha sido processado.
        var settings = await repository.GetSettingsAsync(cancellationToken)
            ?? await OrganizationBootstrap.EnsureAsync(repository, tenant.RequireTenantId(), null, null, cancellationToken);
        return ToDto(settings);
    }

    internal static SettingsDto ToDto(OrganizationSettings s) => new(s.LogoUrl, s.PrimaryColor, s.SecondaryColor, s.FontFamily, s.Radius, s.Terminology);
}

public sealed record UpdateSettingsCommand(string? LogoUrl, string PrimaryColor, string SecondaryColor, string FontFamily, int Radius, IReadOnlyDictionary<string, string>? Terminology) : ICommand<SettingsDto>;

internal sealed class UpdateSettingsHandler(ITenantContext tenant, IOrganizationRepository repository, IAuditLog audit) : ICommandHandler<UpdateSettingsCommand, SettingsDto>
{
    public async Task<Result<SettingsDto>> Handle(UpdateSettingsCommand request, CancellationToken cancellationToken)
    {
        var settings = await repository.GetSettingsAsync(cancellationToken)
            ?? await OrganizationBootstrap.EnsureAsync(repository, tenant.RequireTenantId(), null, null, cancellationToken);

        var appearance = settings.UpdateAppearance(request.LogoUrl, request.PrimaryColor, request.SecondaryColor, request.FontFamily, request.Radius);
        if (appearance.IsFailure)
        {
            return appearance.Error;
        }

        if (request.Terminology is not null)
        {
            var terms = settings.SetTerminology(request.Terminology);
            if (terms.IsFailure)
            {
                return terms.Error;
            }
        }

        await repository.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(AuditActions.SettingsChanged, "settings", settings.Id.ToString(), "Aparência/terminologia alteradas", new { request.PrimaryColor, request.FontFamily, request.Terminology }, cancellationToken);
        return GetSettingsHandler.ToDto(settings);
    }
}

// ---------- Unidades ----------

public sealed record AddressDto(string ZipCode, string Street, string Number, string? Complement, string District, string City, string State, string? CityIbgeCode);

public sealed record OpeningRangeDto(DayOfWeek Day, string Open, string Close);

public sealed record CalendarExceptionDto(DateOnly Date, bool Closed, string? Open, string? Close, string? Description);

public sealed record EstablishmentDto(
    Guid Id,
    string Name,
    string? Document,
    string? StateRegistration,
    string? MunicipalRegistration,
    string TaxRegime,
    AddressDto? Address,
    string? Phone,
    string? Email,
    string TimeZone,
    bool IsHeadquarters,
    bool IsActive,
    bool IsPaused,
    bool IsOpenNow,
    IReadOnlyList<OpeningRangeDto> OpeningHours,
    IReadOnlyList<CalendarExceptionDto> Exceptions);

internal static class EstablishmentMapping
{
    public static EstablishmentDto ToDto(Establishment e, DateTimeOffset now) => new(
        e.Id.Value,
        e.Name,
        e.Document,
        e.StateRegistration,
        e.MunicipalRegistration,
        e.TaxRegime.ToString(),
        e.Address is { } a ? new AddressDto(a.ZipCode, a.Street, a.Number, a.Complement, a.District, a.City, a.State, a.CityIbgeCode) : null,
        e.Phone,
        e.Email,
        e.TimeZone,
        e.IsHeadquarters,
        e.IsActive,
        e.IsPaused,
        e.IsOpenAt(now),
        e.OpeningHours.Select(r => new OpeningRangeDto(r.Day, r.Open.ToString("HH:mm"), r.Close.ToString("HH:mm"))).ToList(),
        e.Exceptions.Select(x => new CalendarExceptionDto(x.Date, x.Closed, x.Open?.ToString("HH:mm"), x.Close?.ToString("HH:mm"), x.Description)).ToList());
}

public sealed record ListEstablishmentsQuery : IQuery<IReadOnlyList<EstablishmentDto>>;

internal sealed class ListEstablishmentsHandler(ITenantContext tenant, IOrganizationRepository repository, Mawi.SharedKernel.Time.IClock clock)
    : IQueryHandler<ListEstablishmentsQuery, IReadOnlyList<EstablishmentDto>>
{
    public async Task<Result<IReadOnlyList<EstablishmentDto>>> Handle(ListEstablishmentsQuery request, CancellationToken cancellationToken)
    {
        var list = await repository.GetEstablishmentsAsync(cancellationToken);
        if (list.Count == 0)
        {
            await OrganizationBootstrap.EnsureAsync(repository, tenant.RequireTenantId(), null, null, cancellationToken);
            list = await repository.GetEstablishmentsAsync(cancellationToken);
        }

        IReadOnlyList<EstablishmentDto> result = list
            .OrderByDescending(e => e.IsHeadquarters)
            .ThenBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(e => EstablishmentMapping.ToDto(e, clock.UtcNow))
            .ToList();
        return Result.Success(result);
    }
}

public sealed record SaveEstablishmentCommand(
    Guid? Id,
    string Name,
    string? Document,
    string? StateRegistration,
    string? MunicipalRegistration,
    string? TaxRegime,
    AddressDto? Address,
    string? Phone,
    string? Email) : ICommand<Guid>;

internal sealed class SaveEstablishmentHandler(ITenantContext tenant, IOrganizationRepository repository) : ICommandHandler<SaveEstablishmentCommand, Guid>
{
    public async Task<Result<Guid>> Handle(SaveEstablishmentCommand request, CancellationToken cancellationToken)
    {
        Establishment establishment;
        if (request.Id is { } id)
        {
            var found = await repository.GetEstablishmentAsync(new EstablishmentId(id), cancellationToken);
            if (found is null)
            {
                return OrganizationErrors.NotFound;
            }

            establishment = found;
        }
        else
        {
            var created = Establishment.Create(tenant.RequireTenantId(), request.Name);
            if (created.IsFailure)
            {
                return created.Error;
            }

            establishment = created.Value;
            repository.AddEstablishment(establishment);
        }

        Address? address = null;
        if (request.Address is { } a)
        {
            var parsed = Address.Create(a.ZipCode, a.Street, a.Number, a.District, a.City, a.State, a.Complement, cityIbgeCode: a.CityIbgeCode);
            if (parsed.IsFailure)
            {
                return parsed.Error;
            }

            address = parsed.Value;
        }

        var regime = Enum.TryParse<TaxRegime>(request.TaxRegime, true, out var r) ? r : TaxRegime.SimplesNacional;
        var updated = establishment.UpdateDetails(request.Name, request.Document, request.StateRegistration, request.MunicipalRegistration, regime, address, request.Phone, request.Email);
        if (updated.IsFailure)
        {
            return updated.Error;
        }

        await repository.SaveChangesAsync(cancellationToken);
        return establishment.Id.Value;
    }
}

public sealed record SetOpeningHoursCommand(Guid EstablishmentId, IReadOnlyList<OpeningRangeDto> Hours, IReadOnlyList<CalendarExceptionDto>? Exceptions) : ICommand;

internal sealed class SetOpeningHoursHandler(IOrganizationRepository repository) : ICommandHandler<SetOpeningHoursCommand>
{
    public async Task<Result> Handle(SetOpeningHoursCommand request, CancellationToken cancellationToken)
    {
        var establishment = await repository.GetEstablishmentAsync(new EstablishmentId(request.EstablishmentId), cancellationToken);
        if (establishment is null)
        {
            return OrganizationErrors.NotFound;
        }

        try
        {
            var ranges = request.Hours.Select(h => new OpeningRange(h.Day, TimeOnly.Parse(h.Open), TimeOnly.Parse(h.Close))).ToList();
            var exceptions = (request.Exceptions ?? []).Select(x => new CalendarException(
                x.Date, x.Closed, x.Open is null ? null : TimeOnly.Parse(x.Open), x.Close is null ? null : TimeOnly.Parse(x.Close), x.Description)).ToList();
            var result = establishment.SetOpeningHours(ranges, exceptions);
            if (result.IsFailure)
            {
                return result;
            }
        }
        catch (FormatException)
        {
            return OrganizationErrors.InvalidHours;
        }

        await repository.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

public sealed record SetEstablishmentStateCommand(Guid EstablishmentId, string Action) : ICommand;

internal sealed class SetEstablishmentStateHandler(IOrganizationRepository repository) : ICommandHandler<SetEstablishmentStateCommand>
{
    public async Task<Result> Handle(SetEstablishmentStateCommand request, CancellationToken cancellationToken)
    {
        var all = await repository.GetEstablishmentsAsync(cancellationToken);
        var establishment = all.FirstOrDefault(e => e.Id.Value == request.EstablishmentId);
        if (establishment is null)
        {
            return OrganizationErrors.NotFound;
        }

        switch (request.Action)
        {
            case "pause":
                establishment.Pause();
                break;
            case "resume":
                establishment.Resume();
                break;
            case "deactivate":
                if (all.Count(e => e.IsActive) <= 1 && establishment.IsActive)
                {
                    return OrganizationErrors.LastActiveEstablishment; // RN-ORG-01
                }

                establishment.Deactivate();
                break;
            case "activate":
                establishment.Activate();
                break;
            default:
                return Error.Validation("org.establishment.invalid_action", "Ação inválida.");
        }

        await repository.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

// ---------- Campos personalizados ----------

public sealed record CustomFieldDto(Guid Id, string Target, string Key, string Label, string Type, IReadOnlyList<string> Options, bool Required, bool VisibleToPublic, int Order, bool IsActive);

public sealed record ListCustomFieldsQuery(string? Target) : IQuery<IReadOnlyList<CustomFieldDto>>;

internal sealed class ListCustomFieldsHandler(IOrganizationRepository repository) : IQueryHandler<ListCustomFieldsQuery, IReadOnlyList<CustomFieldDto>>
{
    public async Task<Result<IReadOnlyList<CustomFieldDto>>> Handle(ListCustomFieldsQuery request, CancellationToken cancellationToken)
    {
        IReadOnlyList<CustomFieldDto> list = (await repository.GetCustomFieldsAsync(request.Target, cancellationToken))
            .OrderBy(f => f.Target).ThenBy(f => f.Order).ThenBy(f => f.Label)
            .Select(ToDto)
            .ToList();
        return Result.Success(list);
    }

    internal static CustomFieldDto ToDto(CustomFieldDefinition f) => new(f.Id, f.Target, f.Key, f.Label, f.Type.ToString(), f.Options, f.Required, f.VisibleToPublic, f.Order, f.IsActive);
}

public sealed record SaveCustomFieldCommand(Guid? Id, string Target, string Key, string Label, string Type, IReadOnlyList<string>? Options, bool Required, bool VisibleToPublic, int Order, bool IsActive = true) : ICommand<Guid>;

internal sealed class SaveCustomFieldHandler(ITenantContext tenant, IOrganizationRepository repository) : ICommandHandler<SaveCustomFieldCommand, Guid>
{
    public async Task<Result<Guid>> Handle(SaveCustomFieldCommand request, CancellationToken cancellationToken)
    {
        CustomFieldDefinition field;
        if (request.Id is { } id)
        {
            var found = await repository.GetCustomFieldAsync(id, cancellationToken);
            if (found is null)
            {
                return OrganizationErrors.NotFound;
            }

            field = found;
        }
        else
        {
            if (!Enum.TryParse<CustomFieldType>(request.Type, true, out var type))
            {
                return Error.Validation("org.custom_field.invalid_type", "Tipo de campo inválido.");
            }

            var existing = await repository.GetCustomFieldsAsync(request.Target, cancellationToken);
            if (existing.Any(f => f.Key == request.Key))
            {
                return OrganizationErrors.FieldKeyTaken;
            }

            var created = CustomFieldDefinition.Create(tenant.RequireTenantId(), request.Target, request.Key, request.Label, type);
            if (created.IsFailure)
            {
                return created.Error;
            }

            field = created.Value;
            repository.AddCustomField(field);
        }

        var updated = field.Update(request.Label, request.Options ?? [], request.Required, request.VisibleToPublic, request.Order);
        if (updated.IsFailure)
        {
            return updated.Error;
        }

        if (request.IsActive)
        {
            field.Activate();
        }
        else
        {
            field.Deactivate(); // RN-ORG-03: oculta sem apagar dados.
        }

        await repository.SaveChangesAsync(cancellationToken);
        return field.Id;
    }
}

// ---------- Tipos de ativo ----------

public sealed record AssetTypeDto(Guid Id, string Code, string Name, IReadOnlyList<AssetFieldDefinition> Fields, bool IsActive);

public sealed record ListAssetTypesQuery : IQuery<IReadOnlyList<AssetTypeDto>>;

internal sealed class ListAssetTypesHandler(IOrganizationRepository repository) : IQueryHandler<ListAssetTypesQuery, IReadOnlyList<AssetTypeDto>>
{
    public async Task<Result<IReadOnlyList<AssetTypeDto>>> Handle(ListAssetTypesQuery request, CancellationToken cancellationToken)
    {
        IReadOnlyList<AssetTypeDto> list = (await repository.GetAssetTypesAsync(cancellationToken))
            .OrderBy(a => a.Name)
            .Select(a => new AssetTypeDto(a.Id, a.Code, a.Name, a.Fields, a.IsActive))
            .ToList();
        return Result.Success(list);
    }
}

public sealed record AddAssetTypeFromPresetCommand(string PresetCode) : ICommand<Guid>;

internal sealed class AddAssetTypeFromPresetHandler(ITenantContext tenant, IOrganizationRepository repository) : ICommandHandler<AddAssetTypeFromPresetCommand, Guid>
{
    public async Task<Result<Guid>> Handle(AddAssetTypeFromPresetCommand request, CancellationToken cancellationToken)
    {
        if (!AssetTypePresets.All.TryGetValue(request.PresetCode, out var preset))
        {
            return Error.Validation("org.asset_type.unknown_preset", "Tipo de ativo desconhecido.");
        }

        var existing = (await repository.GetAssetTypesAsync(cancellationToken)).FirstOrDefault(a => a.Code == request.PresetCode);
        if (existing is not null)
        {
            return existing.Id;
        }

        var type = AssetType.Create(tenant.RequireTenantId(), request.PresetCode, preset.Name, preset.Fields);
        repository.AddAssetType(type);
        await repository.SaveChangesAsync(cancellationToken);
        return type.Id;
    }
}

// ---------- Consultas CNPJ/CEP ----------

public sealed record LookupCompanyQuery(string Cnpj) : IQuery<CompanyLookup>;

internal sealed class LookupCompanyHandler(IBrazilLookup lookup) : IQueryHandler<LookupCompanyQuery, CompanyLookup>
{
    public async Task<Result<CompanyLookup>> Handle(LookupCompanyQuery request, CancellationToken cancellationToken)
    {
        var cnpj = Cnpj.Create(request.Cnpj);
        if (cnpj.IsFailure)
        {
            return cnpj.Error;
        }

        return await lookup.FindCompanyAsync(cnpj.Value.Value, cancellationToken) is { } company
            ? company
            : Error.NotFound("org.lookup.cnpj_not_found", "CNPJ não encontrado na Receita.");
    }
}

public sealed record LookupAddressQuery(string Cep) : IQuery<AddressLookupDto>;

internal sealed class LookupAddressHandler(IBrazilLookup lookup) : IQueryHandler<LookupAddressQuery, AddressLookupDto>
{
    public async Task<Result<AddressLookupDto>> Handle(LookupAddressQuery request, CancellationToken cancellationToken)
    {
        var cep = Cep.Create(request.Cep);
        if (cep.IsFailure)
        {
            return cep.Error;
        }

        return await lookup.FindAddressAsync(cep.Value.Value, cancellationToken) is { } address
            ? address
            : Error.NotFound("org.lookup.cep_not_found", "CEP não encontrado.");
    }
}

/// <summary>API síncrona para outros módulos.</summary>
internal sealed class OrganizationQueries(IOrganizationRepository repository) : IOrganizationQueries
{
    public async Task<bool> IsEstablishmentOpenAsync(Guid establishmentId, DateTimeOffset at, CancellationToken cancellationToken) =>
        await repository.GetEstablishmentAsync(new EstablishmentId(establishmentId), cancellationToken) is { } e && e.IsOpenAt(at);

    public async Task<CompanyProfile?> GetCompanyProfileAsync(Guid? establishmentId, CancellationToken cancellationToken)
    {
        var all = await repository.GetEstablishmentsAsync(cancellationToken);
        var establishment = (establishmentId is { } id ? all.FirstOrDefault(e => e.Id.Value == id) : null)
            ?? all.FirstOrDefault(e => e.IsHeadquarters) ?? all.FirstOrDefault();
        if (establishment is null)
        {
            return null;
        }

        var settings = await repository.GetSettingsAsync(cancellationToken);
        var a = establishment.Address;
        var line = a is null ? null : $"{a.Street}, {a.Number}{(a.Complement is null ? string.Empty : $" — {a.Complement}")} · {a.District}, {a.City}/{a.State} · CEP {(a.ZipCode.Length == 8 ? $"{a.ZipCode[..5]}-{a.ZipCode[5..]}" : a.ZipCode)}";
        return new CompanyProfile(establishment.Name, establishment.Document, establishment.Phone, establishment.Email, line, settings?.PrimaryColor ?? "#1F2937", settings?.LogoUrl);
    }
}
