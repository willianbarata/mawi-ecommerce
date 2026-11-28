using Microsoft.EntityFrameworkCore.Migrations;
using Orbe.Infrastructure.Persistence;

#nullable disable

namespace Orbe.Modules.Payments.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class RestoreStrictTenantRls : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Segurança: a política anterior liberava todas as linhas quando não havia tenant no contexto
            // ("OR tenant vazio"), expondo dados entre empresas em requisições anônimas e jobs. Volta à política estrita.
            migrationBuilder.EnableTenantRls("payments", "channel_configs");
            migrationBuilder.EnableTenantRls("payments", "payment_links");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
