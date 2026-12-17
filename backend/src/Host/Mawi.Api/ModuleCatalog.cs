using Mawi.Modules.Audit.Infrastructure;
using Mawi.Modules.Catalog.Infrastructure;
using Mawi.Modules.Customers.Infrastructure;
using Mawi.Modules.Ecommerce.Infrastructure;
using Mawi.Modules.Files.Infrastructure;
using Mawi.Modules.Finance.Infrastructure;
using Mawi.Modules.Fiscal.Infrastructure;
using Mawi.Modules.Foodservice.Infrastructure;
using Mawi.Modules.Identity.Infrastructure;
using Mawi.Modules.Inventory.Infrastructure;
using Mawi.Modules.Notifications.Infrastructure;
using Mawi.Modules.Organization.Infrastructure;
using Mawi.Modules.Payments.Infrastructure;
using Mawi.Modules.Platform.Infrastructure;
using Mawi.Modules.Pos.Infrastructure;
using Mawi.Modules.Sales.Infrastructure;
using Mawi.Modules.Scheduling.Infrastructure;
using Mawi.Modules.ServiceOrders.Infrastructure;
using Mawi.Modules.Crm.Infrastructure;
using Mawi.Modules.Storefront.Infrastructure;
using Mawi.Modules.Template.Infrastructure;
using Mawi.Web.Modules;

namespace Mawi.Api;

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
