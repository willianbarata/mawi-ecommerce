using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Orbe.Modules.Scheduling.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddServiceVariants : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "variant_durations",
                schema: "scheduling",
                table: "services",
                type: "jsonb",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<Guid>(
                name: "variant_id",
                schema: "scheduling",
                table: "appointments",
                type: "uuid",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "variant_durations",
                schema: "scheduling",
                table: "services");

            migrationBuilder.DropColumn(
                name: "variant_id",
                schema: "scheduling",
                table: "appointments");
        }
    }
}
