using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Orbe.Infrastructure.Persistence;

#nullable disable

namespace Orbe.Modules.Scheduling.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddCommissionClosings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "service_commissions",
                schema: "scheduling",
                table: "professionals",
                type: "jsonb",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<Guid>(
                name: "closing_id",
                schema: "scheduling",
                table: "commissions",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "commission_closings",
                schema: "scheduling",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    professional_id = table.Column<Guid>(type: "uuid", nullable: false),
                    professional_name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    from = table.Column<DateOnly>(type: "date", nullable: false),
                    to = table.Column<DateOnly>(type: "date", nullable: false),
                    total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    entry_count = table.Column<int>(type: "integer", nullable: false),
                    due_date = table.Column<DateOnly>(type: "date", nullable: false),
                    closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_commission_closings", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_commission_closings_tenant_id",
                schema: "scheduling",
                table: "commission_closings",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_commission_closings_tenant_id_professional_id_closed_at",
                schema: "scheduling",
                table: "commission_closings",
                columns: new[] { "tenant_id", "professional_id", "closed_at" });

            migrationBuilder.EnableTenantRls("scheduling", "commission_closings");
            migrationBuilder.GrantAppAccess("scheduling");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "commission_closings",
                schema: "scheduling");

            migrationBuilder.DropColumn(
                name: "service_commissions",
                schema: "scheduling",
                table: "professionals");

            migrationBuilder.DropColumn(
                name: "closing_id",
                schema: "scheduling",
                table: "commissions");
        }
    }
}
