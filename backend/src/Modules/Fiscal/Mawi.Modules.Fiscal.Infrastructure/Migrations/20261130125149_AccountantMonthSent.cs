using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mawi.Modules.Fiscal.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AccountantMonthSent : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "accountant_month_sent",
                schema: "fiscal",
                table: "configs",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "accountant_month_sent",
                schema: "fiscal",
                table: "configs");
        }
    }
}
