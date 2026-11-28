using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Orbe.Modules.Identity.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class NarrowCashierRole : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Caixa não se autoriza sozinho: "pos.*" incluía a permissão de supervisor (pos.cash.supervise).
            migrationBuilder.Sql(@"UPDATE identity.roles
                SET permissions = array_cat(array_remove(permissions, 'pos.*'), ARRAY['pos.sales.write','pos.cash.manage','pos.reports.read'])
                WHERE system_code = 'cashier' AND 'pos.*' = ANY(permissions);");

        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
