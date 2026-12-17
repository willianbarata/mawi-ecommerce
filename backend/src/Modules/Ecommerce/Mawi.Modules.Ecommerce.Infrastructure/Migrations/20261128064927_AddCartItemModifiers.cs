using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mawi.Modules.Ecommerce.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddCartItemModifiers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "modifiers",
                schema: "ecommerce",
                table: "cart_items",
                type: "jsonb",
                nullable: false,
                defaultValue: "[]");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "modifiers",
                schema: "ecommerce",
                table: "cart_items");
        }
    }
}
