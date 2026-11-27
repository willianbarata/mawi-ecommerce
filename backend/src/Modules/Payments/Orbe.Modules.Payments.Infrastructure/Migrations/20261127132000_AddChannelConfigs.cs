using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Orbe.Infrastructure.Persistence;

#nullable disable

namespace Orbe.Modules.Payments.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddChannelConfigs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "channel_configs",
                schema: "payments",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    channel = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    allow_pix = table.Column<bool>(type: "boolean", nullable: false),
                    pix_discount_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    allow_credit_card = table.Column<bool>(type: "boolean", nullable: false),
                    max_installments = table.Column<int>(type: "integer", nullable: false),
                    max_installments_without_interest = table.Column<int>(type: "integer", nullable: false),
                    monthly_interest_rate = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    min_installment_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    allow_boleto = table.Column<bool>(type: "boolean", nullable: false),
                    boleto_discount_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    boleto_due_days = table.Column<int>(type: "integer", nullable: false),
                    allow_cash = table.Column<bool>(type: "boolean", nullable: false),
                    allow_store_credit = table.Column<bool>(type: "boolean", nullable: false),
                    allow_customer_credit = table.Column<bool>(type: "boolean", nullable: false),
                    max_credit_installments = table.Column<int>(type: "integer", nullable: false),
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
                    table.PrimaryKey("pk_channel_configs", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_channel_configs_tenant_id",
                schema: "payments",
                table: "channel_configs",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_channel_configs_tenant_id_channel",
                schema: "payments",
                table: "channel_configs",
                columns: new[] { "tenant_id", "channel" },
                unique: true);

            migrationBuilder.EnableTenantRls("payments", "channel_configs");
            migrationBuilder.Sql(
                """
                DROP POLICY IF EXISTS tenant_isolation ON "payments"."channel_configs";
                CREATE POLICY tenant_isolation ON "payments"."channel_configs"
                  USING (
                    tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid
                    OR current_setting('app.tenant_id', true) = ''
                    OR current_setting('app.tenant_id', true) IS NULL
                  )
                  WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
                """);
            migrationBuilder.GrantAppAccess("payments");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "channel_configs",
                schema: "payments");
        }
    }
}
