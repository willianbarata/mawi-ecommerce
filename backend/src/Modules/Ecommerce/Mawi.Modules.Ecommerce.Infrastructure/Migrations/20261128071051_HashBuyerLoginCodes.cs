using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mawi.Modules.Ecommerce.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class HashBuyerLoginCodes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // O código de login deixa de ficar em texto: a coluna passa a guardar só o hash.
            // Códigos antigos (válidos por 10 min) são invalidados e o texto é apagado.
            migrationBuilder.RenameColumn(
                name: "code",
                schema: "ecommerce",
                table: "customer_login_codes",
                newName: "code_hash");

            migrationBuilder.AlterColumn<string>(
                name: "code_hash",
                schema: "ecommerce",
                table: "customer_login_codes",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(10)",
                oldMaxLength: 10);

            migrationBuilder.Sql("UPDATE ecommerce.customer_login_codes SET code_hash = '', is_used = true;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE ecommerce.customer_login_codes SET code_hash = '', is_used = true;");

            migrationBuilder.AlterColumn<string>(
                name: "code_hash",
                schema: "ecommerce",
                table: "customer_login_codes",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(64)",
                oldMaxLength: 64);

            migrationBuilder.RenameColumn(
                name: "code_hash",
                schema: "ecommerce",
                table: "customer_login_codes",
                newName: "code");
        }
    }
}
