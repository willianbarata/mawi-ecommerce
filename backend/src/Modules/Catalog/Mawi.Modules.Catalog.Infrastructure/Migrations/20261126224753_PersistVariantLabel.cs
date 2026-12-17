using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mawi.Modules.Catalog.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PersistVariantLabel : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "label",
                schema: "catalog",
                table: "variants",
                type: "character varying(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            // Variações já existentes: melhor esforço a partir do jsonb (a ordem original não foi guardada).
            migrationBuilder.Sql("""
                UPDATE catalog.variants v
                SET label = coalesce((SELECT string_agg(value, ' / ') FROM jsonb_each_text(v.attributes::jsonb)), '')
                WHERE v.label = '';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "label",
                schema: "catalog",
                table: "variants");
        }
    }
}
