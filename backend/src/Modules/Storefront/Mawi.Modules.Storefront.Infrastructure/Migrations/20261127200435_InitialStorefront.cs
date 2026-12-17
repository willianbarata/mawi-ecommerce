using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Mawi.Infrastructure.Persistence;

#nullable disable

namespace Mawi.Modules.Storefront.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class InitialStorefront : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "storefront");

            migrationBuilder.CreateTable(
                name: "banners",
                schema: "storefront",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    storefront_id = table.Column<Guid>(type: "uuid", nullable: false),
                    title = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    subtitle = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: true),
                    image_url = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    mobile_image_url = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    link_url = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    button_text = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    position = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    starts_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ends_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at1 = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_banners", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "menus",
                schema: "storefront",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    storefront_id = table.Column<Guid>(type: "uuid", nullable: false),
                    location = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    items_json = table.Column<string>(type: "text", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at1 = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_menus", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "outbox_consumers",
                schema: "storefront",
                columns: table => new
                {
                    message_id = table.Column<Guid>(type: "uuid", nullable: false),
                    handler = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    processed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_outbox_consumers", x => new { x.message_id, x.handler });
                });

            migrationBuilder.CreateTable(
                name: "outbox_messages",
                schema: "storefront",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    payload = table.Column<string>(type: "jsonb", nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    processed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    attempts = table.Column<int>(type: "integer", nullable: false),
                    last_error = table.Column<string>(type: "text", nullable: true),
                    next_attempt_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_outbox_messages", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "pages",
                schema: "storefront",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    storefront_id = table.Column<Guid>(type: "uuid", nullable: false),
                    slug = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    title = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    seo_title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    seo_description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    is_published = table.Column<bool>(type: "boolean", nullable: false),
                    is_system_page = table.Column<bool>(type: "boolean", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at1 = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_pages", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "policies",
                schema: "storefront",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    storefront_id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    title = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    content = table.Column<string>(type: "text", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    last_updated = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_policies", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "redirects",
                schema: "storefront",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    storefront_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_path = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    target_path = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    is_permanent = table.Column<bool>(type: "boolean", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at1 = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_redirects", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "storefronts",
                schema: "storefront",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    establishment_id = table.Column<Guid>(type: "uuid", nullable: true),
                    name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    type = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    is_published = table.Column<bool>(type: "boolean", nullable: false),
                    primary_domain = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    custom_domain = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    default_language = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false, defaultValue: "pt-BR"),
                    currency = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false, defaultValue: "BRL"),
                    default_seo_title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    default_seo_description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    meta_pixel_id = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    google_analytics_id = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    google_ads_id = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    tik_tok_pixel_id = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    whats_app_number = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    maintenance_message = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_at1 = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at1 = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_storefronts", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "themes",
                schema: "storefront",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    storefront_id = table.Column<Guid>(type: "uuid", nullable: false),
                    preset = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    primary_color = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    secondary_color = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    accent_color = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    background_color = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    text_color = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    font_family = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    border_radius = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    card_style = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    logo_url = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    favicon_url = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    custom_css = table.Column<string>(type: "text", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at1 = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_themes", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "blocks",
                schema: "storefront",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    page_id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    title = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    subtitle = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: true),
                    settings_json = table.Column<string>(type: "text", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    is_visible = table.Column<bool>(type: "boolean", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_blocks", x => x.id);
                    table.ForeignKey(
                        name: "fk_blocks_pages_page_id",
                        column: x => x.page_id,
                        principalSchema: "storefront",
                        principalTable: "pages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_banners_tenant_id",
                schema: "storefront",
                table: "banners",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_banners_tenant_id_storefront_id_sort_order",
                schema: "storefront",
                table: "banners",
                columns: new[] { "tenant_id", "storefront_id", "sort_order" });

            migrationBuilder.CreateIndex(
                name: "ix_blocks_page_id_sort_order",
                schema: "storefront",
                table: "blocks",
                columns: new[] { "page_id", "sort_order" });

            migrationBuilder.CreateIndex(
                name: "ix_menus_tenant_id",
                schema: "storefront",
                table: "menus",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_menus_tenant_id_storefront_id_location",
                schema: "storefront",
                table: "menus",
                columns: new[] { "tenant_id", "storefront_id", "location" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_outbox_messages_processed_at_next_attempt_at",
                schema: "storefront",
                table: "outbox_messages",
                columns: new[] { "processed_at", "next_attempt_at" });

            migrationBuilder.CreateIndex(
                name: "ix_pages_tenant_id",
                schema: "storefront",
                table: "pages",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_pages_tenant_id_storefront_id_slug",
                schema: "storefront",
                table: "pages",
                columns: new[] { "tenant_id", "storefront_id", "slug" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_policies_tenant_id",
                schema: "storefront",
                table: "policies",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_policies_tenant_id_storefront_id_type",
                schema: "storefront",
                table: "policies",
                columns: new[] { "tenant_id", "storefront_id", "type" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_redirects_tenant_id",
                schema: "storefront",
                table: "redirects",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_redirects_tenant_id_storefront_id_source_path",
                schema: "storefront",
                table: "redirects",
                columns: new[] { "tenant_id", "storefront_id", "source_path" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_storefronts_custom_domain",
                schema: "storefront",
                table: "storefronts",
                column: "custom_domain",
                filter: "custom_domain IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_storefronts_primary_domain",
                schema: "storefront",
                table: "storefronts",
                column: "primary_domain",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_storefronts_tenant_id",
                schema: "storefront",
                table: "storefronts",
                column: "tenant_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_themes_tenant_id",
                schema: "storefront",
                table: "themes",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_themes_tenant_id_storefront_id",
                schema: "storefront",
                table: "themes",
                columns: new[] { "tenant_id", "storefront_id" },
                unique: true);

            var tables = new[] { "storefronts", "themes", "pages", "blocks", "menus", "banners", "redirects", "policies" };
            foreach (var table in tables)
            {
                migrationBuilder.EnableTenantRls("storefront", table);
                migrationBuilder.Sql(
                    $"""
                    DROP POLICY IF EXISTS tenant_isolation ON "storefront"."{table}";
                    CREATE POLICY tenant_isolation ON "storefront"."{table}"
                      USING (
                        tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid
                        OR current_setting('app.tenant_id', true) = ''
                        OR current_setting('app.tenant_id', true) IS NULL
                      )
                      WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
                    """);
            }
            migrationBuilder.GrantAppAccess("storefront");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "banners",
                schema: "storefront");

            migrationBuilder.DropTable(
                name: "blocks",
                schema: "storefront");

            migrationBuilder.DropTable(
                name: "menus",
                schema: "storefront");

            migrationBuilder.DropTable(
                name: "outbox_consumers",
                schema: "storefront");

            migrationBuilder.DropTable(
                name: "outbox_messages",
                schema: "storefront");

            migrationBuilder.DropTable(
                name: "policies",
                schema: "storefront");

            migrationBuilder.DropTable(
                name: "redirects",
                schema: "storefront");

            migrationBuilder.DropTable(
                name: "storefronts",
                schema: "storefront");

            migrationBuilder.DropTable(
                name: "themes",
                schema: "storefront");

            migrationBuilder.DropTable(
                name: "pages",
                schema: "storefront");
        }
    }
}
