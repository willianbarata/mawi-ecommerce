using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Mawi.Infrastructure.Persistence;

#nullable disable

namespace Mawi.Modules.ServiceOrders.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddServiceVisitsAndProofs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "proof_token",
                schema: "serviceorders",
                table: "service_orders",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "proofs",
                schema: "serviceorders",
                table: "service_orders",
                type: "jsonb",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<string>(
                name: "service_address",
                schema: "serviceorders",
                table: "service_orders",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "visits",
                schema: "serviceorders",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_number = table.Column<long>(type: "bigint", nullable: false),
                    customer_name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    customer_phone = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    asset_label = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    address = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    technician_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    start_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    end_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    check_in_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    check_in_latitude = table.Column<double>(type: "double precision", nullable: true),
                    check_in_longitude = table.Column<double>(type: "double precision", nullable: true),
                    check_out_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    check_out_latitude = table.Column<double>(type: "double precision", nullable: true),
                    check_out_longitude = table.Column<double>(type: "double precision", nullable: true),
                    notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    signed_by = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    signature_file_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_visits", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_service_orders_tenant_id_opened_at",
                schema: "serviceorders",
                table: "service_orders",
                columns: new[] { "tenant_id", "opened_at" });

            migrationBuilder.CreateIndex(
                name: "ix_service_orders_tenant_id_proof_token",
                schema: "serviceorders",
                table: "service_orders",
                columns: new[] { "tenant_id", "proof_token" },
                unique: true,
                filter: "proof_token IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_visits_tenant_id",
                schema: "serviceorders",
                table: "visits",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_visits_tenant_id_order_id",
                schema: "serviceorders",
                table: "visits",
                columns: new[] { "tenant_id", "order_id" });

            migrationBuilder.CreateIndex(
                name: "ix_visits_tenant_id_technician_user_id_start_at",
                schema: "serviceorders",
                table: "visits",
                columns: new[] { "tenant_id", "technician_user_id", "start_at" });

            migrationBuilder.EnableTenantRls("serviceorders", "visits");
            migrationBuilder.GrantAppAccess("serviceorders");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "visits",
                schema: "serviceorders");

            migrationBuilder.DropIndex(
                name: "ix_service_orders_tenant_id_opened_at",
                schema: "serviceorders",
                table: "service_orders");

            migrationBuilder.DropIndex(
                name: "ix_service_orders_tenant_id_proof_token",
                schema: "serviceorders",
                table: "service_orders");

            migrationBuilder.DropColumn(
                name: "proof_token",
                schema: "serviceorders",
                table: "service_orders");

            migrationBuilder.DropColumn(
                name: "proofs",
                schema: "serviceorders",
                table: "service_orders");

            migrationBuilder.DropColumn(
                name: "service_address",
                schema: "serviceorders",
                table: "service_orders");
        }
    }
}
