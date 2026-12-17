using Microsoft.EntityFrameworkCore.Migrations;
using Mawi.Infrastructure.Persistence;

#nullable disable

namespace Mawi.Modules.Storefront.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class RestoreStrictTenantRls : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Segurança: a política anterior liberava todas as linhas quando não havia tenant no contexto
            // ("OR tenant vazio"), expondo dados entre empresas em requisições anônimas e jobs. Volta à política estrita.
            migrationBuilder.EnableTenantRls("storefront", "banners");
            migrationBuilder.EnableTenantRls("storefront", "blocks");
            migrationBuilder.EnableTenantRls("storefront", "menus");
            migrationBuilder.EnableTenantRls("storefront", "pages");
            migrationBuilder.EnableTenantRls("storefront", "policies");
            migrationBuilder.EnableTenantRls("storefront", "redirects");
            migrationBuilder.EnableTenantRls("storefront", "storefronts");
            migrationBuilder.EnableTenantRls("storefront", "themes");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
