using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Mawi.Infrastructure.Persistence;

#nullable disable

namespace Mawi.Modules.Payments.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPaymentLinkSlugIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "payment_link_slugs",
                schema: "payments",
                columns: table => new
                {
                    slug = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_payment_link_slugs", x => x.slug);
                });

            // Índice global (ADR-008): só slug e empresa. Preenche com os links existentes.
            migrationBuilder.Sql("INSERT INTO payments.payment_link_slugs (slug, tenant_id) SELECT slug, tenant_id FROM payments.payment_links ON CONFLICT (slug) DO NOTHING;");
            migrationBuilder.GrantAppAccess("payments");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "payment_link_slugs",
                schema: "payments");
        }
    }
}
