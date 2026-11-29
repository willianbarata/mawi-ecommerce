using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Orbe.Infrastructure.Persistence;

#nullable disable

namespace Orbe.Modules.Scheduling.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddFormsAndRecords : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "form_responses",
                schema: "scheduling",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    template_id = table.Column<Guid>(type: "uuid", nullable: false),
                    template_name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    appointment_id = table.Column<Guid>(type: "uuid", nullable: true),
                    customer_name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    customer_phone = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    answers_protected = table.Column<string>(type: "text", nullable: false),
                    sensitive = table.Column<bool>(type: "boolean", nullable: false),
                    consent_text = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    consent_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    submitted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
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
                    table.PrimaryKey("pk_form_responses", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "form_templates",
                schema: "scheduling",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    sensitive = table.Column<bool>(type: "boolean", nullable: false),
                    consent_text = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    questions = table.Column<string>(type: "jsonb", nullable: false),
                    service_item_ids = table.Column<string>(type: "jsonb", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_form_templates", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "service_records",
                schema: "scheduling",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    appointment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    professional_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    customer_phone = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    notes_protected = table.Column<string>(type: "text", nullable: false),
                    author_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_service_records", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_form_responses_tenant_id",
                schema: "scheduling",
                table: "form_responses",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_form_responses_tenant_id_appointment_id_template_id",
                schema: "scheduling",
                table: "form_responses",
                columns: new[] { "tenant_id", "appointment_id", "template_id" });

            migrationBuilder.CreateIndex(
                name: "ix_form_responses_tenant_id_customer_phone",
                schema: "scheduling",
                table: "form_responses",
                columns: new[] { "tenant_id", "customer_phone" });

            migrationBuilder.CreateIndex(
                name: "ix_form_templates_tenant_id",
                schema: "scheduling",
                table: "form_templates",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_service_records_tenant_id",
                schema: "scheduling",
                table: "service_records",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_service_records_tenant_id_appointment_id",
                schema: "scheduling",
                table: "service_records",
                columns: new[] { "tenant_id", "appointment_id" });

            migrationBuilder.CreateIndex(
                name: "ix_service_records_tenant_id_customer_phone",
                schema: "scheduling",
                table: "service_records",
                columns: new[] { "tenant_id", "customer_phone" });

            foreach (var table in new[] { "form_templates", "form_responses", "service_records" })
            {
                migrationBuilder.EnableTenantRls("scheduling", table);
            }

            migrationBuilder.GrantAppAccess("scheduling");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "form_responses",
                schema: "scheduling");

            migrationBuilder.DropTable(
                name: "form_templates",
                schema: "scheduling");

            migrationBuilder.DropTable(
                name: "service_records",
                schema: "scheduling");
        }
    }
}
