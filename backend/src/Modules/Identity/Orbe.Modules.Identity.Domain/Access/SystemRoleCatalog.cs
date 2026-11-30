using Orbe.Modules.Identity.Contracts;

namespace Orbe.Modules.Identity.Domain.Access;

/// <summary>
/// Papéis padrão criados em todo tenant (docs/20 §20.2). Permissões de módulos que ainda não existem
/// já são declaradas por curinga de módulo, para valerem quando o módulo for ativado.
/// </summary>
public static class SystemRoleCatalog
{
    public sealed record Definition(string Code, string Name, string[] Permissions);

    public static IReadOnlyList<Definition> Defaults { get; } =
    [
        new(SystemRoles.Owner, "Proprietário", ["*"]),
        new(SystemRoles.Manager, "Gerente", ["identity.*", "org.*", "catalog.*", "inventory.*", "customers.*", "sales.*", "payments.*", "fiscal.*", "finance.*", "crm.*", "ecommerce.*", "foodservice.*", "scheduling.*", "pos.*", "serviceorders.*", "reports.*", "files.*", "template.*"]),
        new(SystemRoles.Cashier, "Caixa", ["pos.sales.write", "pos.cash.manage", "pos.reports.read", "sales.orders.read", "sales.orders.write", "customers.customers.read", "customers.customers.write", "catalog.items.read"]),
        new(SystemRoles.Attendant, "Atendente", ["sales.orders.read", "sales.orders.write", "sales.quotes.*", "customers.customers.*", "scheduling.appointments.*", "serviceorders.orders.*", "crm.crm.*", "catalog.items.read"]),
        new(SystemRoles.Waiter, "Garçom", ["foodservice.tables.*", "foodservice.tabs.*", "catalog.items.read"]),
        new(SystemRoles.Kitchen, "Cozinha", ["foodservice.kds.*"]),
        new(SystemRoles.Professional, "Profissional", ["scheduling.own.*", "customers.customers.read", "files.files.write"]),
        new(SystemRoles.Technician, "Técnico", ["serviceorders.own.*", "customers.customers.read", "catalog.items.read", "files.files.write"]),
        new(SystemRoles.Courier, "Entregador", ["foodservice.deliveries.own"]),
        new(SystemRoles.Finance, "Financeiro", ["finance.*", "reports.*", "sales.orders.read"]),
        new(SystemRoles.Accountant, "Contador (somente leitura)", ["fiscal.documents.read", "fiscal.exports.read", "finance.view", "reports.view"]),
    ];
}
