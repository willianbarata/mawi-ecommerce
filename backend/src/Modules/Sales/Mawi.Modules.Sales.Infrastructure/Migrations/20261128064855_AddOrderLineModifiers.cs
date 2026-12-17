using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mawi.Modules.Sales.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddOrderLineModifiers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "modifiers",
                schema: "sales",
                table: "order_lines",
                type: "jsonb",
                nullable: false,
                defaultValue: "[]");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "modifiers",
                schema: "sales",
                table: "order_lines");
        }
    }
}
