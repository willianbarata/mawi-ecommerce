using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Mawi.Infrastructure.Persistence;

#nullable disable

namespace Mawi.Modules.ServiceOrders.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddServiceOrderExtras : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "checklists",
                schema: "serviceorders",
                table: "service_orders",
                type: "jsonb",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "completed_at",
                schema: "serviceorders",
                table: "service_orders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "contract_id",
                schema: "serviceorders",
                table: "service_orders",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "parts_arrived_at",
                schema: "serviceorders",
                table: "service_orders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "resume_status",
                schema: "serviceorders",
                table: "service_orders",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "source",
                schema: "serviceorders",
                table: "service_orders",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "panel");

            migrationBuilder.AddColumn<decimal>(
                name: "storage_fee",
                schema: "serviceorders",
                table: "service_orders",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "time_entries",
                schema: "serviceorders",
                table: "service_orders",
                type: "jsonb",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<Guid>(
                name: "warranty_of_id",
                schema: "serviceorders",
                table: "service_orders",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "warranty_of_number",
                schema: "serviceorders",
                table: "service_orders",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "complementary",
                schema: "serviceorders",
                table: "service_order_items",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "covered",
                schema: "serviceorders",
                table: "service_order_items",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "reserved",
                schema: "serviceorders",
                table: "service_order_items",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "checklist_templates",
                schema: "serviceorders",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    stage = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    fields = table.Column<string>(type: "jsonb", nullable: false),
                    type_ids = table.Column<string>(type: "jsonb", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_checklist_templates", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "maintenance_contracts",
                schema: "serviceorders",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    customer_phone = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    asset_id = table.Column<Guid>(type: "uuid", nullable: true),
                    asset_label = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    type_id = table.Column<Guid>(type: "uuid", nullable: false),
                    services = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    interval_months = table.Column<int>(type: "integer", nullable: false),
                    start_date = table.Column<DateOnly>(type: "date", nullable: false),
                    end_date = table.Column<DateOnly>(type: "date", nullable: true),
                    lead_days = table.Column<int>(type: "integer", nullable: false),
                    value = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    generated = table.Column<int>(type: "integer", nullable: false),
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
                    table.PrimaryKey("pk_maintenance_contracts", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "settings",
                schema: "serviceorders",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    storage_grace_days = table.Column<int>(type: "integer", nullable: false),
                    storage_fee_per_day = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    ready_notice = table.Column<bool>(type: "boolean", nullable: false),
                    public_requests = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_settings", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_service_orders_tenant_id_customer_phone_opened_at",
                schema: "serviceorders",
                table: "service_orders",
                columns: new[] { "tenant_id", "customer_phone", "opened_at" },
                filter: "source = 'public'");

            migrationBuilder.CreateIndex(
                name: "ix_checklist_templates_tenant_id",
                schema: "serviceorders",
                table: "checklist_templates",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_maintenance_contracts_tenant_id",
                schema: "serviceorders",
                table: "maintenance_contracts",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_maintenance_contracts_tenant_id_customer_id",
                schema: "serviceorders",
                table: "maintenance_contracts",
                columns: new[] { "tenant_id", "customer_id" });

            migrationBuilder.CreateIndex(
                name: "ix_settings_tenant_id",
                schema: "serviceorders",
                table: "settings",
                column: "tenant_id",
                unique: true);

            foreach (var table in new[] { "checklist_templates", "maintenance_contracts", "settings" })
            {
                migrationBuilder.EnableTenantRls("serviceorders", table);
            }

            migrationBuilder.GrantAppAccess("serviceorders");

            // Peças já aprovadas antes desta versão foram reservadas na aprovação: marca para a liberação funcionar.
            migrationBuilder.Sql("""
                UPDATE serviceorders.service_order_items i SET reserved = true
                FROM serviceorders.service_orders o
                WHERE i.service_order_id = o.id AND i.kind = 'Part' AND i.status = 'Approved' AND NOT i.applied
                  AND o.status IN ('Approved', 'InProgress', 'WaitingParts') AND o.requires_approval;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "checklist_templates",
                schema: "serviceorders");

            migrationBuilder.DropTable(
                name: "maintenance_contracts",
                schema: "serviceorders");

            migrationBuilder.DropTable(
                name: "settings",
                schema: "serviceorders");

            migrationBuilder.DropIndex(
                name: "ix_service_orders_tenant_id_customer_phone_opened_at",
                schema: "serviceorders",
                table: "service_orders");

            migrationBuilder.DropColumn(
                name: "checklists",
                schema: "serviceorders",
                table: "service_orders");

            migrationBuilder.DropColumn(
                name: "completed_at",
                schema: "serviceorders",
                table: "service_orders");

            migrationBuilder.DropColumn(
                name: "contract_id",
                schema: "serviceorders",
                table: "service_orders");

            migrationBuilder.DropColumn(
                name: "parts_arrived_at",
                schema: "serviceorders",
                table: "service_orders");

            migrationBuilder.DropColumn(
                name: "resume_status",
                schema: "serviceorders",
                table: "service_orders");

            migrationBuilder.DropColumn(
                name: "source",
                schema: "serviceorders",
                table: "service_orders");

            migrationBuilder.DropColumn(
                name: "storage_fee",
                schema: "serviceorders",
                table: "service_orders");

            migrationBuilder.DropColumn(
                name: "time_entries",
                schema: "serviceorders",
                table: "service_orders");

            migrationBuilder.DropColumn(
                name: "warranty_of_id",
                schema: "serviceorders",
                table: "service_orders");

            migrationBuilder.DropColumn(
                name: "warranty_of_number",
                schema: "serviceorders",
                table: "service_orders");

            migrationBuilder.DropColumn(
                name: "complementary",
                schema: "serviceorders",
                table: "service_order_items");

            migrationBuilder.DropColumn(
                name: "covered",
                schema: "serviceorders",
                table: "service_order_items");

            migrationBuilder.DropColumn(
                name: "reserved",
                schema: "serviceorders",
                table: "service_order_items");
        }
    }
}
