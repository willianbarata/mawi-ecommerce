using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Orbe.Infrastructure.Persistence;

#nullable disable

namespace Orbe.Modules.ServiceOrders.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class InitialServiceOrders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "serviceorders");

            migrationBuilder.CreateTable(
                name: "outbox_consumers",
                schema: "serviceorders",
                columns: table => new
                {
                    message_id = table.Column<Guid>(type: "uuid", nullable: false),
                    handler = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    processed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_outbox_consumers", x => new { x.message_id, x.handler });
                });

            migrationBuilder.CreateTable(
                name: "outbox_messages",
                schema: "serviceorders",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    payload = table.Column<string>(type: "jsonb", nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    processed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    attempts = table.Column<int>(type: "integer", nullable: false),
                    last_error = table.Column<string>(type: "text", nullable: true),
                    next_attempt_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_outbox_messages", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "service_order_counters",
                schema: "serviceorders",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    last = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_service_order_counters", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "service_order_types",
                schema: "serviceorders",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    requires_approval = table.Column<bool>(type: "boolean", nullable: false),
                    default_due_days = table.Column<int>(type: "integer", nullable: false),
                    warranty_days = table.Column<int>(type: "integer", nullable: false),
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
                    table.PrimaryKey("pk_service_order_types", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "service_orders",
                schema: "serviceorders",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<long>(type: "bigint", nullable: false),
                    type_id = table.Column<Guid>(type: "uuid", nullable: false),
                    type_name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: true),
                    customer_name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    customer_phone = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    asset_id = table.Column<Guid>(type: "uuid", nullable: true),
                    asset_label = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    report = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    diagnosis = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    priority = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    due_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    technician_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    requires_approval = table.Column<bool>(type: "boolean", nullable: false),
                    warranty_days = table.Column<int>(type: "integer", nullable: false),
                    quote_version = table.Column<int>(type: "integer", nullable: false),
                    quote_token = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    quote_expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    approved_by = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    tracking_token = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: true),
                    opened_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    delivered_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    warranty_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    cancel_reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    history = table.Column<string>(type: "jsonb", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_service_orders", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "service_order_items",
                schema: "serviceorders",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    variant_id = table.Column<Guid>(type: "uuid", nullable: true),
                    description = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    unit_price = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    option_group = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    applied = table.Column<bool>(type: "boolean", nullable: false),
                    applied_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    service_order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_service_order_items", x => x.id);
                    table.ForeignKey(
                        name: "fk_service_order_items_service_orders_service_order_id",
                        column: x => x.service_order_id,
                        principalSchema: "serviceorders",
                        principalTable: "service_orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_outbox_messages_processed_at_next_attempt_at",
                schema: "serviceorders",
                table: "outbox_messages",
                columns: new[] { "processed_at", "next_attempt_at" });

            migrationBuilder.CreateIndex(
                name: "ix_service_order_counters_tenant_id",
                schema: "serviceorders",
                table: "service_order_counters",
                column: "tenant_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_service_order_items_service_order_id",
                schema: "serviceorders",
                table: "service_order_items",
                column: "service_order_id");

            migrationBuilder.CreateIndex(
                name: "ix_service_order_types_tenant_id",
                schema: "serviceorders",
                table: "service_order_types",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_service_orders_tenant_id",
                schema: "serviceorders",
                table: "service_orders",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_service_orders_tenant_id_asset_id",
                schema: "serviceorders",
                table: "service_orders",
                columns: new[] { "tenant_id", "asset_id" },
                filter: "asset_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_service_orders_tenant_id_customer_id",
                schema: "serviceorders",
                table: "service_orders",
                columns: new[] { "tenant_id", "customer_id" });

            migrationBuilder.CreateIndex(
                name: "ix_service_orders_tenant_id_number",
                schema: "serviceorders",
                table: "service_orders",
                columns: new[] { "tenant_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_service_orders_tenant_id_quote_token",
                schema: "serviceorders",
                table: "service_orders",
                columns: new[] { "tenant_id", "quote_token" },
                unique: true,
                filter: "quote_token IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_service_orders_tenant_id_status",
                schema: "serviceorders",
                table: "service_orders",
                columns: new[] { "tenant_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_service_orders_tenant_id_tracking_token",
                schema: "serviceorders",
                table: "service_orders",
                columns: new[] { "tenant_id", "tracking_token" },
                unique: true);

            foreach (var table in new[] { "service_order_types", "service_order_counters", "service_orders", "service_order_items" })
            {
                migrationBuilder.EnableTenantRls("serviceorders", table);
            }

            migrationBuilder.GrantAppAccess("serviceorders");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "outbox_consumers",
                schema: "serviceorders");

            migrationBuilder.DropTable(
                name: "outbox_messages",
                schema: "serviceorders");

            migrationBuilder.DropTable(
                name: "service_order_counters",
                schema: "serviceorders");

            migrationBuilder.DropTable(
                name: "service_order_items",
                schema: "serviceorders");

            migrationBuilder.DropTable(
                name: "service_order_types",
                schema: "serviceorders");

            migrationBuilder.DropTable(
                name: "service_orders",
                schema: "serviceorders");
        }
    }
}
