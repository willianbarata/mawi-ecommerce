using System.Diagnostics;
using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Npgsql;
using Orbe.Api.IntegrationTests.Infrastructure;
using Orbe.Infrastructure.Persistence;
using Xunit.Abstractions;

namespace Orbe.Api.IntegrationTests.Performance;

/// <summary>
/// F2-QA-02: busca do catálogo com 100 mil itens responde em menos de 200 ms no p95
/// (medido de ponta a ponta pela API: autenticação, filtro de tenant, RLS, consulta e serialização).
/// Mede desempenho: roda só com ORBE_PERF_TESTS=1, isolado, numa máquina sem outros processos pesados:
///   $env:ORBE_PERF_TESTS=1; dotnet test --filter "Category=Performance"
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Performance")]
public sealed class CatalogSearchPerformanceTests(ApiFixture fixture, ITestOutputHelper output)
{
    private const int Items = 100_000;
    private const double P95BudgetMs = 200;

    [PerformanceFact]
    public async Task F2_QA_02_busca_com_100_mil_itens_p95_abaixo_de_200ms()
    {
        var tenant = Guid.CreateVersion7();
        await SeedAsync(tenant);
        var client = fixture.Factory.ClientFor(tenant, "*");

        // Mistura realista: palavra comum, duas palavras, SKU, palavra rara, sem resultado e listagem sem filtro.
        string[] queries =
        [
            "filtro", "pastilha freio", "camiseta azul", "SKU-0054321", "oleo 5w30", "parafuso inox",
            "cabo", "xyzinexistente", "lampada led", "pneu aro 15", string.Empty, "kit", "bateria 60",
        ];

        foreach (var q in queries)
        {
            // Aquecimento: compila consultas e popula caches de plano.
            (await client.GetAsync(Url(q))).EnsureSuccessStatusCode();
        }

        var timings = new List<double>();
        var perQuery = queries.ToDictionary(q => q, _ => new List<double>());
        for (var round = 0; round < 8; round++)
        {
            foreach (var q in queries)
            {
                var watch = Stopwatch.StartNew();
                var response = await client.GetAsync(Url(q));
                watch.Stop();
                response.StatusCode.ShouldBe(HttpStatusCode.OK);
                timings.Add(watch.Elapsed.TotalMilliseconds);
                perQuery[q].Add(watch.Elapsed.TotalMilliseconds);
            }
        }

        foreach (var (q, list) in perQuery.OrderByDescending(x => x.Value.Average()))
        {
            output.WriteLine($"  '{q}': média {list.Average():F1} ms");
        }

        timings.Sort();
        var p50 = timings[(int)(timings.Count * 0.50)];
        var p95 = timings[(int)Math.Ceiling(timings.Count * 0.95) - 1];
        output.WriteLine($"{timings.Count} buscas em {Items:N0} itens — p50 {p50:F1} ms · p95 {p95:F1} ms · máx {timings[^1]:F1} ms");
        p95.ShouldBeLessThan(P95BudgetMs);
    }

    private static string Url(string q) => string.IsNullOrEmpty(q) ? "/api/v1/catalog/items?pageSize=25" : $"/api/v1/catalog/items?pageSize=25&q={Uri.EscapeDataString(q)}";

    private async Task SeedAsync(Guid tenant)
    {
        var connectionString = fixture.Factory.Services.GetRequiredService<IOptions<DatabaseOptions>>().Value.ConnectionString;
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandTimeout = 300;

        // Insere como a aplicação (papel sem BYPASSRLS), dentro do tenant — mesmo caminho de segurança da produção.
        command.CommandText = """
            SELECT set_config('app.tenant_id', @tenant, false);
            INSERT INTO catalog.items (id, tenant_id, type, name, slug, sku, unit, fractional, price, status, track_stock, origin,
                search_text, barcodes, channels, cross_references, custom_fields, images, kit_components, modifier_group_ids,
                price_history, tags, created_at)
            SELECT gen_random_uuid(), @tenant::uuid, 'Product', n.name, 'item-' || g, 'SKU-' || lpad(g::text, 7, '0'), 'UN', false,
                (g % 500) + 0.9, 'Active', true, 0,
                lower(n.name || ' sku-' || lpad(g::text, 7, '0')),
                ARRAY[lpad((7890000000000 + g)::text, 13, '0')], ARRAY['pos','ecommerce'], ARRAY[]::text[], '{}'::jsonb, ARRAY[]::text[],
                '[]'::jsonb, ARRAY[]::uuid[], '[]'::jsonb, ARRAY[]::text[], now()
            FROM generate_series(1, @count) g
            CROSS JOIN LATERAL (
                SELECT (ARRAY['Filtro','Pastilha','Camiseta','Oleo','Parafuso','Cabo','Lampada','Pneu','Bateria','Kit','Calca','Tenis','Cerveja','Arroz','Sabonete'])[1 + g % 15]
                    || ' ' || (ARRAY['freio','azul','5w30','inox','flexivel','led','aro 15','60ah','basica','premium','integral','lata','neutro','sport','eco'])[1 + (g / 15) % 15]
                    || ' ' || (ARRAY['P','M','G','1L','500g','10mm','2m','12V','Gol','Uno','HB20','Onix'])[1 + (g / 225) % 12]
                    || ' ' || (g % 997) AS name
            ) n;
            ANALYZE catalog.items;
            """;
        command.Parameters.AddWithValue("tenant", tenant.ToString());
        command.Parameters.AddWithValue("count", Items);
        var watch = Stopwatch.StartNew();
        await command.ExecuteNonQueryAsync();
        output.WriteLine($"Seed de {Items:N0} itens em {watch.Elapsed.TotalSeconds:F1} s");
    }
}

/// <summary>Teste de desempenho: ignorado na suíte normal (resultado depende da carga da máquina).</summary>
public sealed class PerformanceFactAttribute : FactAttribute
{
    public PerformanceFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("ORBE_PERF_TESTS") != "1")
        {
            Skip = "Defina ORBE_PERF_TESTS=1 para medir desempenho (ver docs/adr/ADR-009).";
        }
    }
}
