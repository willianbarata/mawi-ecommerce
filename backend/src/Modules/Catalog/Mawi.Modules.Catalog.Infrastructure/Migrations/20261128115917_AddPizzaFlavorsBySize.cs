using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mawi.Modules.Catalog.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPizzaFlavorsBySize : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "kind",
                schema: "catalog",
                table: "modifier_groups",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Standard");

            migrationBuilder.AddColumn<string>(
                name: "variant_limits",
                schema: "catalog",
                table: "modifier_groups",
                type: "jsonb",
                nullable: false,
                defaultValue: "[]");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "kind",
                schema: "catalog",
                table: "modifier_groups");

            migrationBuilder.DropColumn(
                name: "variant_limits",
                schema: "catalog",
                table: "modifier_groups");
        }
    }
}
