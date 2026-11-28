using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;
using Orbe.Infrastructure.Persistence;

#nullable disable

namespace Orbe.Modules.Foodservice.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class InitialFoodservice : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "foodservice");

            migrationBuilder.CreateTable(
                name: "courier_settlements",
                schema: "foodservice",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    courier_id = table.Column<Guid>(type: "uuid", nullable: false),
                    courier_name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    settled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    deliveries = table.Column<int>(type: "integer", nullable: false),
                    fees_total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    cash_collected = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    balance = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    notes = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    order_ids = table.Column<List<Guid>>(type: "uuid[]", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_courier_settlements", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "couriers",
                schema: "foodservice",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    phone = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    vehicle = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    user_id = table.Column<Guid>(type: "uuid", nullable: true),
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
                    table.PrimaryKey("pk_couriers", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "delivery_areas",
                schema: "foodservice",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    fee = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    minimum_order = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    eta_min_minutes = table.Column<int>(type: "integer", nullable: false),
                    eta_max_minutes = table.Column<int>(type: "integer", nullable: false),
                    min_km = table.Column<decimal>(type: "numeric(8,2)", precision: 8, scale: 2, nullable: true),
                    max_km = table.Column<decimal>(type: "numeric(8,2)", precision: 8, scale: 2, nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    districts = table.Column<List<string>>(type: "text[]", nullable: false),
                    polygon = table.Column<string>(type: "jsonb", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_delivery_areas", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "menu_periods",
                schema: "foodservice",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    starts = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    ends = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    category_ids = table.Column<List<Guid>>(type: "uuid[]", nullable: false),
                    days = table.Column<string>(type: "jsonb", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_menu_periods", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "orders",
                schema: "foodservice",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<long>(type: "bigint", nullable: false),
                    token = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    payment_method = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    change_for = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    paid = table.Column<bool>(type: "boolean", nullable: false),
                    customer_name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    customer_phone = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    address = table.Column<string>(type: "jsonb", nullable: true),
                    area_name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    items_total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    delivery_fee = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    discount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    notes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    scheduled_for = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    eta_min_minutes = table.Column<int>(type: "integer", nullable: false),
                    eta_max_minutes = table.Column<int>(type: "integer", nullable: false),
                    pix_code = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    charge_id = table.Column<Guid>(type: "uuid", nullable: true),
                    placed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    accepted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ready_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    dispatched_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    cancel_reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    courier_id = table.Column<Guid>(type: "uuid", nullable: true),
                    courier_name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    alert_sent_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    settlement_id = table.Column<Guid>(type: "uuid", nullable: true),
                    client_key = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    history = table.Column<string>(type: "jsonb", nullable: false),
                    lines = table.Column<string>(type: "jsonb", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_orders", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "outbox_consumers",
                schema: "foodservice",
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
                schema: "foodservice",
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
                name: "pending_acceptances",
                schema: "foodservice",
                columns: table => new
                {
                    food_order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    due_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_pending_acceptances", x => x.food_order_id);
                });

            migrationBuilder.CreateTable(
                name: "settings",
                schema: "foodservice",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    acceptance_mode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    prep_time_min_minutes = table.Column<int>(type: "integer", nullable: false),
                    prep_time_max_minutes = table.Column<int>(type: "integer", nullable: false),
                    store_paused = table.Column<bool>(type: "boolean", nullable: false),
                    delivery_paused = table.Column<bool>(type: "boolean", nullable: false),
                    pause_message = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    delivery_enabled = table.Column<bool>(type: "boolean", nullable: false),
                    pickup_enabled = table.Column<bool>(type: "boolean", nullable: false),
                    minimum_order = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    allow_scheduling = table.Column<bool>(type: "boolean", nullable: false),
                    max_schedule_days = table.Column<int>(type: "integer", nullable: false),
                    unaccepted_alert_minutes = table.Column<int>(type: "integer", nullable: false),
                    online_pix_enabled = table.Column<bool>(type: "boolean", nullable: false),
                    cash_on_delivery_enabled = table.Column<bool>(type: "boolean", nullable: false),
                    card_on_delivery_enabled = table.Column<bool>(type: "boolean", nullable: false),
                    pix_on_delivery_enabled = table.Column<bool>(type: "boolean", nullable: false),
                    origin_latitude = table.Column<double>(type: "double precision", nullable: true),
                    origin_longitude = table.Column<double>(type: "double precision", nullable: true),
                    alert_phone = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    alert_email = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    hours = table.Column<string>(type: "jsonb", nullable: false),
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
                name: "ix_courier_settlements_tenant_id",
                schema: "foodservice",
                table: "courier_settlements",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_courier_settlements_tenant_id_courier_id",
                schema: "foodservice",
                table: "courier_settlements",
                columns: new[] { "tenant_id", "courier_id" });

            migrationBuilder.CreateIndex(
                name: "ix_couriers_tenant_id",
                schema: "foodservice",
                table: "couriers",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_couriers_tenant_id_user_id",
                schema: "foodservice",
                table: "couriers",
                columns: new[] { "tenant_id", "user_id" },
                unique: true,
                filter: "user_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_delivery_areas_tenant_id",
                schema: "foodservice",
                table: "delivery_areas",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_menu_periods_tenant_id",
                schema: "foodservice",
                table: "menu_periods",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_orders_tenant_id",
                schema: "foodservice",
                table: "orders",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_orders_tenant_id_client_key",
                schema: "foodservice",
                table: "orders",
                columns: new[] { "tenant_id", "client_key" },
                unique: true,
                filter: "client_key IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_orders_tenant_id_courier_id",
                schema: "foodservice",
                table: "orders",
                columns: new[] { "tenant_id", "courier_id" });

            migrationBuilder.CreateIndex(
                name: "ix_orders_tenant_id_order_id",
                schema: "foodservice",
                table: "orders",
                columns: new[] { "tenant_id", "order_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_orders_tenant_id_status_placed_at",
                schema: "foodservice",
                table: "orders",
                columns: new[] { "tenant_id", "status", "placed_at" });

            migrationBuilder.CreateIndex(
                name: "ix_orders_tenant_id_token",
                schema: "foodservice",
                table: "orders",
                columns: new[] { "tenant_id", "token" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_outbox_messages_processed_at_next_attempt_at",
                schema: "foodservice",
                table: "outbox_messages",
                columns: new[] { "processed_at", "next_attempt_at" });

            migrationBuilder.CreateIndex(
                name: "ix_pending_acceptances_due_at",
                schema: "foodservice",
                table: "pending_acceptances",
                column: "due_at");

            migrationBuilder.CreateIndex(
                name: "ux_settings_tenant",
                schema: "foodservice",
                table: "settings",
                column: "tenant_id",
                unique: true);

            // Isolamento por tenant (docs/10 §6.3). pending_acceptances é índice global sem RLS (ADR-008): só ids e horário.
            foreach (var table in new[] { "settings", "menu_periods", "delivery_areas", "orders", "couriers", "courier_settlements" })
            {
                migrationBuilder.EnableTenantRls("foodservice", table);
            }

            migrationBuilder.GrantAppAccess("foodservice");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "courier_settlements",
                schema: "foodservice");

            migrationBuilder.DropTable(
                name: "couriers",
                schema: "foodservice");

            migrationBuilder.DropTable(
                name: "delivery_areas",
                schema: "foodservice");

            migrationBuilder.DropTable(
                name: "menu_periods",
                schema: "foodservice");

            migrationBuilder.DropTable(
                name: "orders",
                schema: "foodservice");

            migrationBuilder.DropTable(
                name: "outbox_consumers",
                schema: "foodservice");

            migrationBuilder.DropTable(
                name: "outbox_messages",
                schema: "foodservice");

            migrationBuilder.DropTable(
                name: "pending_acceptances",
                schema: "foodservice");

            migrationBuilder.DropTable(
                name: "settings",
                schema: "foodservice");
        }
    }
}
