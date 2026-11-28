using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Orbe.Modules.Sales.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class FixKitComponentsDefault : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // A coluna nasceu com padrão "" (vira {} no jsonb) e quebrava a leitura dos pedidos antigos,
            // que esperam uma lista. Corrige os dados e o padrão.
            migrationBuilder.Sql("UPDATE sales.order_lines SET kit_components = '[]'::jsonb WHERE jsonb_typeof(kit_components) <> 'array';");
            migrationBuilder.Sql("ALTER TABLE sales.order_lines ALTER COLUMN kit_components SET DEFAULT '[]'::jsonb;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
