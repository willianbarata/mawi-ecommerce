using Orbe.Modules.Audit.Infrastructure;
using Orbe.Modules.Catalog.Infrastructure;
using Orbe.Modules.Customers.Infrastructure;
using Orbe.Modules.Ecommerce.Infrastructure;
using Orbe.Modules.Files.Infrastructure;
using Orbe.Modules.Finance.Infrastructure;
using Orbe.Modules.Fiscal.Infrastructure;
using Orbe.Modules.Foodservice.Infrastructure;
using Orbe.Modules.Identity.Infrastructure;
using Orbe.Modules.Inventory.Infrastructure;
using Orbe.Modules.Notifications.Infrastructure;
using Orbe.Modules.Organization.Infrastructure;
using Orbe.Modules.Payments.Infrastructure;
using Orbe.Modules.Platform.Infrastructure;
using Orbe.Modules.Pos.Infrastructure;
using Orbe.Modules.Sales.Infrastructure;
using Orbe.Modules.Scheduling.Infrastructure;
using Orbe.Modules.ServiceOrders.Infrastructure;
using Orbe.Modules.Crm.Infrastructure;
using Orbe.Modules.Storefront.Infrastructure;
using Orbe.Modules.Template.Infrastructure;
using Orbe.Web.Modules;

namespace Orbe.Api;

/// <summary>Lista de módulos compostos neste host. Novo módulo = uma linha aqui.</summary>
public static class ModuleCatalog
{
    public static IReadOnlyList<IModule> All { get; } =
    [
        new PlatformModule(),
        new IdentityModule(),
        new OrganizationModule(),
        new AuditModule(),
        new FilesModule(),
        new CatalogModule(),
        new CustomersModule(),
        new InventoryModule(),
        new SalesModule(),
        new PaymentsModule(),
        new FinanceModule(),
        new FiscalModule(),
        new NotificationsModule(),
        new StorefrontModule(),
        new EcommerceModule(),
        new FoodserviceModule(),
        new PosModule(),
        new SchedulingModule(),
        new ServiceOrdersModule(),
        new CrmModule(),
        new TemplateModule(),
    ];
}
