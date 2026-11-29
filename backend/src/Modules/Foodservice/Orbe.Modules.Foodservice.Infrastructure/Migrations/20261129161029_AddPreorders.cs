using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Orbe.Infrastructure.Persistence;

#nullable disable

namespace Orbe.Modules.Foodservice.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPreorders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "preorder_products",
                schema: "foodservice",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    lead_time_hours = table.Column<int>(type: "integer", nullable: false),
                    daily_capacity = table.Column<int>(type: "integer", nullable: false),
                    deposit_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_preorder_products", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "preorders",
                schema: "foodservice",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    token = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    customer_name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    customer_phone = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ready_date = table.Column<DateOnly>(type: "date", nullable: false),
                    ready_time = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    notes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    deposit = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    source = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    lines = table.Column<string>(type: "jsonb", nullable: false),
                    payments = table.Column<string>(type: "jsonb", nullable: false),
                    created_at1 = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_preorders", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_preorder_products_tenant_id",
                schema: "foodservice",
                table: "preorder_products",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_preorder_products_tenant_id_item_id",
                schema: "foodservice",
                table: "preorder_products",
                columns: new[] { "tenant_id", "item_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_preorders_tenant_id",
                schema: "foodservice",
                table: "preorders",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_preorders_tenant_id_ready_date",
                schema: "foodservice",
                table: "preorders",
                columns: new[] { "tenant_id", "ready_date" });

            migrationBuilder.CreateIndex(
                name: "ix_preorders_tenant_id_token",
                schema: "foodservice",
                table: "preorders",
                columns: new[] { "tenant_id", "token" },
                unique: true);

            foreach (var table in new[] { "preorder_products", "preorders" })
            {
                migrationBuilder.EnableTenantRls("foodservice", table);
            }

            migrationBuilder.GrantAppAccess("foodservice");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "preorder_products",
                schema: "foodservice");

            migrationBuilder.DropTable(
                name: "preorders",
                schema: "foodservice");
        }
    }
}
