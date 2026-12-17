using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Mawi.Infrastructure.Persistence;

#nullable disable

namespace Mawi.Modules.Scheduling.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddClasses : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "class_bookings",
                schema: "scheduling",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    class_session_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    customer_phone = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    booked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    checked_in_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    package_balance_id = table.Column<Guid>(type: "uuid", nullable: true),
                    source = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_class_bookings", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "class_sessions",
                schema: "scheduling",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    service_item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    professional_id = table.Column<Guid>(type: "uuid", nullable: false),
                    resource_id = table.Column<Guid>(type: "uuid", nullable: true),
                    start_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    end_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    capacity = table.Column<int>(type: "integer", nullable: false),
                    booked_count = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_class_sessions", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_class_bookings_tenant_id",
                schema: "scheduling",
                table: "class_bookings",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_class_bookings_tenant_id_class_session_id",
                schema: "scheduling",
                table: "class_bookings",
                columns: new[] { "tenant_id", "class_session_id" });

            migrationBuilder.CreateIndex(
                name: "ix_class_bookings_tenant_id_class_session_id_customer_phone",
                schema: "scheduling",
                table: "class_bookings",
                columns: new[] { "tenant_id", "class_session_id", "customer_phone" },
                unique: true,
                filter: "status <> 'Canceled'");

            migrationBuilder.CreateIndex(
                name: "ix_class_sessions_tenant_id",
                schema: "scheduling",
                table: "class_sessions",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_class_sessions_tenant_id_start_at",
                schema: "scheduling",
                table: "class_sessions",
                columns: new[] { "tenant_id", "start_at" });

            migrationBuilder.EnableTenantRls("scheduling", "class_sessions");
            migrationBuilder.EnableTenantRls("scheduling", "class_bookings");
            migrationBuilder.GrantAppAccess("scheduling");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "class_bookings",
                schema: "scheduling");

            migrationBuilder.DropTable(
                name: "class_sessions",
                schema: "scheduling");
        }
    }
}
