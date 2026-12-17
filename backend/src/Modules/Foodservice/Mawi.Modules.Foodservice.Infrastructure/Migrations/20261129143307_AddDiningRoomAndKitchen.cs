using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Mawi.Infrastructure.Persistence;

#nullable disable

namespace Mawi.Modules.Foodservice.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddDiningRoomAndKitchen : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "dining_areas",
                schema: "foodservice",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    order = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_dining_areas", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "dining_settings",
                schema: "foodservice",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    service_fee_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    couvert_per_person = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    approve_qr_orders = table.Column<bool>(type: "boolean", nullable: false),
                    kds_warn_minutes = table.Column<int>(type: "integer", nullable: false),
                    kds_late_minutes = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_dining_settings", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "dining_tables",
                schema: "foodservice",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    area_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    seats = table.Column<int>(type: "integer", nullable: false),
                    qr_token = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    waiter_called_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_dining_tables", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "kitchen_stations",
                schema: "foodservice",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    is_default = table.Column<bool>(type: "boolean", nullable: false),
                    print_terminal_id = table.Column<Guid>(type: "uuid", nullable: true),
                    show_on_kds = table.Column<bool>(type: "boolean", nullable: false),
                    category_ids = table.Column<string>(type: "jsonb", nullable: false),
                    item_ids = table.Column<string>(type: "jsonb", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_kitchen_stations", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "kitchen_tickets",
                schema: "foodservice",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    station_id = table.Column<Guid>(type: "uuid", nullable: false),
                    station_name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    source = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    source_id = table.Column<Guid>(type: "uuid", nullable: false),
                    label = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ready_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    done_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    items = table.Column<string>(type: "jsonb", nullable: false),
                    created_at1 = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_kitchen_tickets", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "tabs",
                schema: "foodservice",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    table_id = table.Column<Guid>(type: "uuid", nullable: true),
                    label = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    people = table.Column<int>(type: "integer", nullable: false),
                    customer_name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    waiter_id = table.Column<Guid>(type: "uuid", nullable: true),
                    waiter_name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    opened_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    service_fee_removed = table.Column<bool>(type: "boolean", nullable: false),
                    service_fee_removed_by = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    order_id = table.Column<Guid>(type: "uuid", nullable: true),
                    order_number = table.Column<long>(type: "bigint", nullable: true),
                    items = table.Column<string>(type: "jsonb", nullable: false),
                    payments = table.Column<string>(type: "jsonb", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_tabs", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_dining_areas_tenant_id",
                schema: "foodservice",
                table: "dining_areas",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_dining_settings_tenant_id",
                schema: "foodservice",
                table: "dining_settings",
                column: "tenant_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_dining_tables_tenant_id",
                schema: "foodservice",
                table: "dining_tables",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_dining_tables_tenant_id_number",
                schema: "foodservice",
                table: "dining_tables",
                columns: new[] { "tenant_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_dining_tables_tenant_id_qr_token",
                schema: "foodservice",
                table: "dining_tables",
                columns: new[] { "tenant_id", "qr_token" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_kitchen_stations_tenant_id",
                schema: "foodservice",
                table: "kitchen_stations",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_kitchen_tickets_tenant_id",
                schema: "foodservice",
                table: "kitchen_tickets",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_kitchen_tickets_tenant_id_source_id",
                schema: "foodservice",
                table: "kitchen_tickets",
                columns: new[] { "tenant_id", "source_id" });

            migrationBuilder.CreateIndex(
                name: "ix_kitchen_tickets_tenant_id_station_id_status_created_at",
                schema: "foodservice",
                table: "kitchen_tickets",
                columns: new[] { "tenant_id", "station_id", "status", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_tabs_tenant_id",
                schema: "foodservice",
                table: "tabs",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_tabs_tenant_id_status",
                schema: "foodservice",
                table: "tabs",
                columns: new[] { "tenant_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_tabs_tenant_id_table_id_status",
                schema: "foodservice",
                table: "tabs",
                columns: new[] { "tenant_id", "table_id", "status" });

            // Isolamento por tenant (docs/10 §6.3).
            foreach (var table in new[] { "dining_settings", "dining_areas", "dining_tables", "tabs", "kitchen_stations", "kitchen_tickets" })
            {
                migrationBuilder.EnableTenantRls("foodservice", table);
            }

            migrationBuilder.GrantAppAccess("foodservice");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "dining_areas",
                schema: "foodservice");

            migrationBuilder.DropTable(
                name: "dining_settings",
                schema: "foodservice");

            migrationBuilder.DropTable(
                name: "dining_tables",
                schema: "foodservice");

            migrationBuilder.DropTable(
                name: "kitchen_stations",
                schema: "foodservice");

            migrationBuilder.DropTable(
                name: "kitchen_tickets",
                schema: "foodservice");

            migrationBuilder.DropTable(
                name: "tabs",
                schema: "foodservice");
        }
    }
}
