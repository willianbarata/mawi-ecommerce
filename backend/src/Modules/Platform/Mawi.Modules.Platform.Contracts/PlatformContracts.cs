using Mawi.SharedKernel.Events;

namespace Mawi.Modules.Platform.Contracts;

public static class PlatformModuleInfo
{
    public const string Code = "platform";
    public const string Schema = "platform";
}

public static class PlatformPermissions
{
    public const string TenantRead = "platform.tenant.read";
    public const string ModulesWrite = "platform.modules.write";
    public const string DomainsWrite = "platform.domains.write";
    public const string SubscriptionWrite = "platform.subscription.write";
}

/// <summary>Códigos dos módulos licenciáveis (docs/10 §7).</summary>
public static class ModuleCodes
{
    // Núcleo: sempre ativos.
    public static readonly string[] Core =
    [
        "platform", "identity", "org", "catalog", "inventory", "customers", "sales", "payments", "fiscal", "finance",
        "notifications", "files", "audit", "reports", "template",
    ];

    public const string Crm = "crm";
    public const string Ecommerce = "ecommerce";
    public const string Menu = "foodservice";
    public const string Scheduling = "scheduling";
    public const string Pos = "pos";
    public const string ServiceOrders = "serviceorders";

    public static readonly string[] Commercial = [Crm, Ecommerce, Menu, Scheduling, Pos, ServiceOrders];
}

public sealed record TenantCreatedIntegrationEvent(Guid TenantId, string Name, string ProfileCode, string Slug) : IntegrationEvent(TenantId);

public sealed record ModuleEnabledIntegrationEvent(Guid TenantId, string ModuleCode) : IntegrationEvent(TenantId);

public sealed record ModuleDisabledIntegrationEvent(Guid TenantId, string ModuleCode) : IntegrationEvent(TenantId);

public sealed record TenantStatusChangedIntegrationEvent(Guid TenantId, string Status) : IntegrationEvent(TenantId);
