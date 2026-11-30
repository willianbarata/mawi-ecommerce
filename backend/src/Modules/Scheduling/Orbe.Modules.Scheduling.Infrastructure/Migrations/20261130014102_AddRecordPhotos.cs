using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Orbe.Modules.Scheduling.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddRecordPhotos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "photo_file_ids",
                schema: "scheduling",
                table: "service_records",
                type: "jsonb",
                nullable: false,
                defaultValue: "[]");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "photo_file_ids",
                schema: "scheduling",
                table: "service_records");
        }
    }
}
