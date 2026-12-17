using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mawi.Modules.Catalog.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class SearchByNameAndVehicles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "ix_items_tenant_id_name",
                schema: "catalog",
                table: "items",
                columns: new[] { "tenant_id", "name" });

            // Itens já cadastrados: marca/modelo do veículo passam a fazer parte do texto de busca.
            // (Executa com o papel de migração; sem BYPASSRLS ele não altera linhas — os itens se atualizam ao salvar.)
            migrationBuilder.Sql("""
                UPDATE catalog.items i
                SET search_text = left(i.search_text || ' ' || lower(unaccent(v.vehicles)), 4000)
                FROM (
                    SELECT item_id, string_agg(make || ' ' || model, ' ') AS vehicles
                    FROM catalog.vehicle_applications
                    GROUP BY item_id
                ) v
                WHERE v.item_id = i.id;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_items_tenant_id_name",
                schema: "catalog",
                table: "items");
        }
    }
}
