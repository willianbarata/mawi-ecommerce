using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Orbe.Infrastructure.Persistence;

#nullable disable

namespace Orbe.Modules.Scheduling.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddResources : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "resource_ids",
                schema: "scheduling",
                table: "services",
                type: "jsonb",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<Guid>(
                name: "resource_id",
                schema: "scheduling",
                table: "appointments",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "resources",
                schema: "scheduling",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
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
                    table.PrimaryKey("pk_resources", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_resources_tenant_id",
                schema: "scheduling",
                table: "resources",
                column: "tenant_id");

            // F9-BE-01: sala/equipamento é exclusivo — o banco recusa dois atendimentos ativos no mesmo recurso e intervalo,
            // inclusive encaixe (o encaixe libera o profissional, não a sala).
            migrationBuilder.Sql("""
                ALTER TABLE scheduling.appointments ADD CONSTRAINT ex_appointments_resource_overlap
                EXCLUDE USING gist (tenant_id WITH =, resource_id WITH =, tstzrange(start_at, blocked_until, '[)') WITH &&)
                WHERE (resource_id IS NOT NULL AND status NOT IN ('Canceled', 'NoShow', 'Expired'));
                """);

            migrationBuilder.EnableTenantRls("scheduling", "resources");
            migrationBuilder.GrantAppAccess("scheduling");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("ALTER TABLE scheduling.appointments DROP CONSTRAINT IF EXISTS ex_appointments_resource_overlap;");

            migrationBuilder.DropTable(
                name: "resources",
                schema: "scheduling");

            migrationBuilder.DropColumn(
                name: "resource_ids",
                schema: "scheduling",
                table: "services");

            migrationBuilder.DropColumn(
                name: "resource_id",
                schema: "scheduling",
                table: "appointments");
        }
    }
}
