using Microsoft.EntityFrameworkCore.Migrations;
using Mawi.Infrastructure.Persistence;

#nullable disable

namespace Mawi.Modules.Ecommerce.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class RestoreStrictTenantRls : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Segurança: a política anterior liberava todas as linhas quando não havia tenant no contexto
            // ("OR tenant vazio"), expondo dados entre empresas em requisições anônimas e jobs. Volta à política estrita.
            migrationBuilder.EnableTenantRls("ecommerce", "abandoned_cart_notifications");
            migrationBuilder.EnableTenantRls("ecommerce", "back_in_stock_subscriptions");
            migrationBuilder.EnableTenantRls("ecommerce", "cart_items");
            migrationBuilder.EnableTenantRls("ecommerce", "carts");
            migrationBuilder.EnableTenantRls("ecommerce", "checkout_sessions");
            migrationBuilder.EnableTenantRls("ecommerce", "customer_login_codes");
            migrationBuilder.EnableTenantRls("ecommerce", "product_reviews");
            migrationBuilder.EnableTenantRls("ecommerce", "shipping_rules");
            migrationBuilder.EnableTenantRls("ecommerce", "showcase_leads");
            migrationBuilder.EnableTenantRls("ecommerce", "wishlists");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
