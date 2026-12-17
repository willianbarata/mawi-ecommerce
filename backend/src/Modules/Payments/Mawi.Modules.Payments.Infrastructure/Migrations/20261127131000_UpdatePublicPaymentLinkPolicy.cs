using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mawi.Modules.Payments.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class UpdatePublicPaymentLinkPolicy : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DROP POLICY IF EXISTS tenant_isolation ON "payments"."payment_links";
                CREATE POLICY tenant_isolation ON "payments"."payment_links"
                  USING (
                    tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid
                    OR current_setting('app.tenant_id', true) = ''
                    OR current_setting('app.tenant_id', true) IS NULL
                  )
                  WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DROP POLICY IF EXISTS tenant_isolation ON "payments"."payment_links";
                CREATE POLICY tenant_isolation ON "payments"."payment_links"
                  USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid)
                  WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
                """);
        }
    }
}
