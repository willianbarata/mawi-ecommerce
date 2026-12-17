using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mawi.Modules.Scheduling.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddHomeService : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "at_home",
                schema: "scheduling",
                table: "services",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "travel_minutes",
                schema: "scheduling",
                table: "services",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "address",
                schema: "scheduling",
                table: "appointments",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "at_home",
                schema: "scheduling",
                table: "services");

            migrationBuilder.DropColumn(
                name: "travel_minutes",
                schema: "scheduling",
                table: "services");

            migrationBuilder.DropColumn(
                name: "address",
                schema: "scheduling",
                table: "appointments");
        }
    }
}
