using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Orbe.Infrastructure.Persistence;

#nullable disable

namespace Orbe.Modules.Ecommerce.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class EcommerceExtensions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "abandoned_cart_notifications",
                schema: "ecommerce",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    storefront_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cart_id = table.Column<Guid>(type: "uuid", nullable: false),
                    channel = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    recipient = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    stage = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    sent_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_abandoned_cart_notifications", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "back_in_stock_subscriptions",
                schema: "ecommerce",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    storefront_id = table.Column<Guid>(type: "uuid", nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    variant_id = table.Column<Guid>(type: "uuid", nullable: true),
                    email = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    phone = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    is_notified = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    notified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at1 = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_back_in_stock_subscriptions", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "product_reviews",
                schema: "ecommerce",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    storefront_id = table.Column<Guid>(type: "uuid", nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    rating = table.Column<int>(type: "integer", nullable: false),
                    title = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    comment = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    moderated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    moderated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    moderation_notes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_at1 = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_product_reviews", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "showcase_leads",
                schema: "ecommerce",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    storefront_id = table.Column<Guid>(type: "uuid", nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: true),
                    name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    email = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    phone = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    message = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_at1 = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_showcase_leads", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "wishlists",
                schema: "ecommerce",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    storefront_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_at1 = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_wishlists", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_abandoned_cart_notifications_storefront_id_cart_id_stage",
                schema: "ecommerce",
                table: "abandoned_cart_notifications",
                columns: new[] { "storefront_id", "cart_id", "stage" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_abandoned_cart_notifications_tenant_id",
                schema: "ecommerce",
                table: "abandoned_cart_notifications",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_back_in_stock_subscriptions_storefront_id_item_id_is_notifi",
                schema: "ecommerce",
                table: "back_in_stock_subscriptions",
                columns: new[] { "storefront_id", "item_id", "is_notified" });

            migrationBuilder.CreateIndex(
                name: "ix_back_in_stock_subscriptions_tenant_id",
                schema: "ecommerce",
                table: "back_in_stock_subscriptions",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_product_reviews_storefront_id_customer_id",
                schema: "ecommerce",
                table: "product_reviews",
                columns: new[] { "storefront_id", "customer_id" });

            migrationBuilder.CreateIndex(
                name: "ix_product_reviews_storefront_id_item_id_status",
                schema: "ecommerce",
                table: "product_reviews",
                columns: new[] { "storefront_id", "item_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_product_reviews_tenant_id",
                schema: "ecommerce",
                table: "product_reviews",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_showcase_leads_storefront_id_status",
                schema: "ecommerce",
                table: "showcase_leads",
                columns: new[] { "storefront_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_showcase_leads_tenant_id",
                schema: "ecommerce",
                table: "showcase_leads",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_wishlists_storefront_id_customer_id_item_id",
                schema: "ecommerce",
                table: "wishlists",
                columns: new[] { "storefront_id", "customer_id", "item_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_wishlists_tenant_id",
                schema: "ecommerce",
                table: "wishlists",
                column: "tenant_id");

            var tables = new[] { "abandoned_cart_notifications", "back_in_stock_subscriptions", "product_reviews", "showcase_leads", "wishlists" };
            foreach (var table in tables)
            {
                migrationBuilder.EnableTenantRls("ecommerce", table);
                migrationBuilder.Sql(
                    $"""
                    DROP POLICY IF EXISTS tenant_isolation ON "ecommerce"."{table}";
                    CREATE POLICY tenant_isolation ON "ecommerce"."{table}"
                      USING (
                        tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid
                        OR current_setting('app.tenant_id', true) = ''
                        OR current_setting('app.tenant_id', true) IS NULL
                      )
                      WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
                    """);
            }
            migrationBuilder.GrantAppAccess("ecommerce");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "abandoned_cart_notifications",
                schema: "ecommerce");

            migrationBuilder.DropTable(
                name: "back_in_stock_subscriptions",
                schema: "ecommerce");

            migrationBuilder.DropTable(
                name: "product_reviews",
                schema: "ecommerce");

            migrationBuilder.DropTable(
                name: "showcase_leads",
                schema: "ecommerce");

            migrationBuilder.DropTable(
                name: "wishlists",
                schema: "ecommerce");
        }
    }
}
