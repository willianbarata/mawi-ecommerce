using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Orbe.Infrastructure.Persistence;

#nullable disable

namespace Orbe.Modules.Storefront.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddStorefrontDomainIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "storefront_domains",
                schema: "storefront",
                columns: table => new
                {
                    host = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    storefront_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_storefront_domains", x => x.host);
                });

            migrationBuilder.CreateIndex(
                name: "ix_storefront_domains_storefront_id",
                schema: "storefront",
                table: "storefront_domains",
                column: "storefront_id");

            // Índice global (ADR-008): só domínio e ids, sem RLS. Preenche com as vitrines existentes
            // (executa com o papel de migração; sem BYPASSRLS, as vitrines entram no índice ao serem salvas).
            migrationBuilder.Sql("""
                INSERT INTO storefront.storefront_domains (host, tenant_id, storefront_id)
                SELECT lower(primary_domain), tenant_id, id FROM storefront.storefronts WHERE primary_domain <> ''
                UNION
                SELECT lower(custom_domain), tenant_id, id FROM storefront.storefronts WHERE custom_domain IS NOT NULL AND custom_domain <> ''
                ON CONFLICT (host) DO NOTHING;
                """);
            migrationBuilder.GrantAppAccess("storefront");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "storefront_domains",
                schema: "storefront");
        }
    }
}
