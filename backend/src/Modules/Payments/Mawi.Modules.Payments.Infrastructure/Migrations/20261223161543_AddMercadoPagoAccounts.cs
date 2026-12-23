using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Mawi.Infrastructure.Persistence;

#nullable disable

namespace Mawi.Modules.Payments.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddMercadoPagoAccounts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "charge_index",
                schema: "payments",
                columns: table => new
                {
                    charge_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_charge_index", x => x.charge_id);
                });

            migrationBuilder.CreateTable(
                name: "oauth_states",
                schema: "payments",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    state_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    verifier_cipher = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    used_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_oauth_states", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "payment_accounts",
                schema: "payments",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    provider = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    external_user_id = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    public_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    access_token_cipher = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    refresh_token_cipher = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    token_expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    live_mode = table.Column<bool>(type: "boolean", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    connected_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_payment_accounts", x => x.id);
                });

            // Índice global (ADR-008): só ids. Preenche com as cobranças existentes.
            migrationBuilder.Sql("INSERT INTO payments.charge_index (charge_id, tenant_id) SELECT id, tenant_id FROM payments.charges ON CONFLICT (charge_id) DO NOTHING;");

            // Até aqui só existiu o Pix simulado (sem dinheiro): das cobranças em aberto repetidas, fica a mais nova de cada pedido.
            migrationBuilder.Sql("""
                UPDATE payments.charges c SET status = 'Expired'
                WHERE c.status = 'Pending' AND EXISTS (
                    SELECT 1 FROM payments.charges n
                    WHERE n.order_id = c.order_id AND n.status = 'Pending' AND (n.created_on, n.id) > (c.created_on, c.id));
                """);

            migrationBuilder.CreateIndex(
                name: "ix_charges_order_id",
                schema: "payments",
                table: "charges",
                column: "order_id",
                unique: true,
                filter: "status = 'Pending'");

            migrationBuilder.CreateIndex(
                name: "ix_oauth_states_state_hash",
                schema: "payments",
                table: "oauth_states",
                column: "state_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_oauth_states_tenant_id",
                schema: "payments",
                table: "oauth_states",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_payment_accounts_tenant_id",
                schema: "payments",
                table: "payment_accounts",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_payment_accounts_tenant_id_provider",
                schema: "payments",
                table: "payment_accounts",
                columns: new[] { "tenant_id", "provider" },
                unique: true);

            migrationBuilder.EnableTenantRls("payments", "payment_accounts");
            migrationBuilder.EnableTenantRls("payments", "oauth_states");
            migrationBuilder.GrantAppAccess("payments");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "charge_index",
                schema: "payments");

            migrationBuilder.DropTable(
                name: "oauth_states",
                schema: "payments");

            migrationBuilder.DropTable(
                name: "payment_accounts",
                schema: "payments");

            migrationBuilder.DropIndex(
                name: "ix_charges_order_id",
                schema: "payments",
                table: "charges");
        }
    }
}
