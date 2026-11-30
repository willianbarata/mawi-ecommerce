using Orbe.SharedKernel.Events;

namespace Orbe.Modules.Customers.Contracts;

public static class CustomersModuleInfo
{
    public const string Code = "customers";
    public const string Schema = "customers";
}

public static class CustomersPermissions
{
    public const string Read = "customers.customers.read";
    public const string Write = "customers.customers.write";
    public const string Merge = "customers.customers.merge";
    public const string Privacy = "customers.privacy.manage";
}

/// <summary>Finalidades de consentimento (LGPD — RN-CUS-04).</summary>
public static class ConsentPurposes
{
    public const string MarketingWhatsApp = "marketing_whatsapp";
    public const string MarketingEmail = "marketing_email";
    public const string MarketingSms = "marketing_sms";
    public const string HealthData = "health_data";

    public static readonly string[] All = [MarketingWhatsApp, MarketingEmail, MarketingSms, HealthData];
}

public sealed record CustomerSummary(Guid Id, string Name, string? Document, string? Phone, string? Email);

/// <summary>Cliente ativo para segmentação (CRM): contato, aniversário, tags e consentimentos concedidos.</summary>
public sealed record CustomerDirectoryEntry(Guid Id, string Name, string? Phone, string? Email, DateOnly? BirthDate, IReadOnlyList<string> Tags, IReadOnlyList<string> Consents, DateTimeOffset CreatedAt);

/// <summary>Ativo do cliente para outros módulos (OS): tipo, nome e campos públicos (sem senha).</summary>
public sealed record CustomerAssetSummary(Guid Id, Guid CustomerId, string AssetType, string Name, IReadOnlyDictionary<string, string> Fields)
{
    /// <summary>Rótulo curto: nome + placa/IMEI/série quando houver.</summary>
    public string Label => Fields.TryGetValue("plate", out var plate) ? $"{Name} · {plate}"
        : Fields.TryGetValue("imei", out var imei) ? $"{Name} · IMEI {imei}"
        : Fields.TryGetValue("serial", out var serial) ? $"{Name} · {serial}"
        : Name;
}

/// <summary>Consulta síncrona para outros módulos (vendas, agenda, OS, CRM).</summary>
public interface ICustomerQueries
{
    Task<CustomerSummary?> GetAsync(Guid customerId, CancellationToken cancellationToken);

    Task<bool> HasConsentAsync(Guid customerId, string purpose, CancellationToken cancellationToken);

    Task<CustomerSummary?> FindByContactAsync(string? email, string? phone, string? document, CancellationToken cancellationToken);

    Task<Guid> GetOrCreateCustomerAsync(string name, string? email, string? phone, string? document, CancellationToken cancellationToken);

    /// <summary>Ativo do cliente (null se não for dele ou não existir).</summary>
    Task<CustomerAssetSummary?> GetAssetAsync(Guid customerId, Guid assetId, CancellationToken cancellationToken);

    /// <summary>Clientes ativos (sem mesclados/anonimizados) para segmentos e campanhas; sem filtro, todos.</summary>
    Task<IReadOnlyList<CustomerDirectoryEntry>> ListDirectoryAsync(IReadOnlyCollection<Guid>? ids, CancellationToken cancellationToken);
}

public sealed record CustomerCreatedIntegrationEvent(Guid TenantId, Guid CustomerId, string Name) : IntegrationEvent(TenantId);

/// <summary>Outros módulos repontam vendas, agendamentos e OS do cliente removido para o que ficou.</summary>
public sealed record CustomersMergedIntegrationEvent(Guid TenantId, Guid KeptCustomerId, Guid RemovedCustomerId) : IntegrationEvent(TenantId);

public sealed record CustomerConsentChangedIntegrationEvent(Guid TenantId, Guid CustomerId, string Purpose, bool Granted) : IntegrationEvent(TenantId);
