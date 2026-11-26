namespace Orbe.Modules.Organization.Contracts;

public static class OrganizationModuleInfo
{
    public const string Code = "org";
    public const string Schema = "org";
}

public static class OrganizationPermissions
{
    public const string SettingsRead = "org.settings.read";
    public const string SettingsWrite = "org.settings.write";
    public const string EstablishmentsRead = "org.establishments.read";
    public const string EstablishmentsWrite = "org.establishments.write";
    public const string CustomFieldsWrite = "org.custom-fields.write";
}

/// <summary>Entidades que aceitam campos personalizados (docs/10 §6.5).</summary>
public static class CustomFieldTargets
{
    public static readonly string[] All = ["customer", "product", "asset", "service_order", "appointment", "order"];
}

/// <summary>Consulta síncrona para outros módulos (ex.: Agendamento perguntando se a unidade está aberta).</summary>
public interface IOrganizationQueries
{
    Task<bool> IsEstablishmentOpenAsync(Guid establishmentId, DateTimeOffset at, CancellationToken cancellationToken);

    /// <summary>Dados da unidade (ou da matriz) para documentos: orçamento, recibo, comanda.</summary>
    Task<CompanyProfile?> GetCompanyProfileAsync(Guid? establishmentId, CancellationToken cancellationToken);
}

public sealed record CompanyProfile(string Name, string? Document, string? Phone, string? Email, string? AddressLine, string PrimaryColor, string? LogoUrl);
