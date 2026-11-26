using System.Net;
using System.Net.Http.Json;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Npgsql;
using Orbe.Api.IntegrationTests.Infrastructure;
using Orbe.Infrastructure.Persistence;

namespace Orbe.Api.IntegrationTests.Modules;

[Collection(ApiCollection.Name)]
public sealed class CatalogEndpointTests(ApiFixture fixture)
{
    private const string Items = "/api/v1/catalog/items";

    private sealed record Summary(Guid Id, string Name, string? Sku, decimal Price, string Status, int Variants);

    private sealed record Paged(List<Summary> Items, long TotalCount);

    private sealed record Variant(Guid Id, Dictionary<string, string> Attributes, string Label, string? Sku, decimal? Price);

    private sealed record Fiscal(string? Ncm, string? Cfop, int Origin);

    private sealed record PriceChange(decimal From, decimal To);

    private sealed record Item(Guid Id, string Name, string? Sku, decimal Price, string Unit, bool Fractional, List<string> Barcodes, Fiscal Fiscal, List<Variant> Variants, List<PriceChange> PriceHistory);

    private sealed record ImportResult(int Created, int Updated, List<ImportError> Errors);

    private sealed record ImportError(int Line, string Message);

    private HttpClient Owner() => fixture.Factory.ClientFor(Guid.CreateVersion7(), "*");

    private static async Task<Guid> Create(HttpClient c, object body)
    {
        var r = await c.PostAsJsonAsync(Items, body);
        r.StatusCode.ShouldBe(HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
        return await r.Content.ReadFromJsonAsync<Guid>();
    }

    [Fact]
    public async Task Cadastro_completo_com_fiscal_codigos_e_historico_de_preco()
    {
        var c = Owner();
        var id = await Create(c, new
        {
            type = "Product",
            name = "Coca-Cola 2L",
            sku = "coca2l",
            price = 12.9m,
            unit = "UN",
            barcodes = new[] { "7894900011517" },
            fiscal = new { ncm = "2202.10.00", cfop = "5102", origin = 0, taxCode = "102" },
        });

        await c.PutAsJsonAsync($"{Items}/{id}", new { type = "Product", name = "Coca-Cola 2L", sku = "COCA2L", price = 13.5m, unit = "UN" });
        var item = await c.GetFromJsonAsync<Item>($"{Items}/{id}");
        item!.Sku.ShouldBe("COCA2L");
        item.Fiscal.Ncm.ShouldBe("22021000");
        item.Barcodes.ShouldBe(["7894900011517"]);
        item.PriceHistory.ShouldContain(p => p.From == 12.9m && p.To == 13.5m);
    }

    [Fact]
    public async Task F2_BE_21_cadastro_alteracao_e_preco_publicam_eventos_no_outbox()
    {
        var c = Owner();
        var id = await Create(c, new { type = "Product", name = "Evento", sku = $"EV{Guid.NewGuid():N}"[..12], price = 10m, unit = "UN" });
        (await c.PutAsJsonAsync($"{Items}/{id}", new { type = "Product", name = "Evento 2", price = 11m, unit = "UN" })).EnsureSuccessStatusCode();

        var connectionString = fixture.Factory.Services.GetRequiredService<IOptions<DatabaseOptions>>().Value.ConnectionString;
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT type FROM catalog.outbox_messages WHERE payload::text LIKE @id";
        command.Parameters.AddWithValue("id", $"%{id}%");
        var types = new List<string>();
        await using (var reader = await command.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                types.Add(reader.GetString(0));
            }
        }

        types.Count(t => t.Contains("CatalogItemCreatedIntegrationEvent", StringComparison.Ordinal)).ShouldBe(1);
        types.Count(t => t.Contains("CatalogItemUpdatedIntegrationEvent", StringComparison.Ordinal)).ShouldBe(1);
        types.Count(t => t.Contains("CatalogItemPriceChangedIntegrationEvent", StringComparison.Ordinal)).ShouldBe(1);
    }

    [Theory]
    [InlineData("Thermal40x25", 3)]
    [InlineData("Shelf60x40", 3)]
    [InlineData("A4Sheet", 1)]
    public async Task F2_BE_12_etiquetas_em_pdf_por_item_e_variacao(string layout, int expectedPages)
    {
        var c = Owner();
        var id = await Create(c, new { type = "Product", name = "Camiseta Básica", sku = $"CB{Guid.NewGuid():N}"[..10], price = 59.9m, compareAtPrice = 79.9m, unit = "UN", barcodes = new[] { "7894900011517" } });
        var grid = await c.PostAsJsonAsync($"{Items}/{id}/grid", new { attributes = new[] { new { attribute = "Tamanho", values = new[] { "P" } } } });
        var variant = (await grid.Content.ReadFromJsonAsync<List<Variant>>())![0];

        var r = await c.PostAsJsonAsync("/api/v1/catalog/labels", new
        {
            layout,
            showPrice = true,
            lines = new object[] { new { itemId = id, copies = 2 }, new { itemId = id, variantId = variant.Id, copies = 1 } },
        });

        r.StatusCode.ShouldBe(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
        r.Content.Headers.ContentType!.MediaType.ShouldBe("application/pdf");
        var pdf = Encoding.Latin1.GetString(await r.Content.ReadAsByteArrayAsync());
        pdf.ShouldStartWith("%PDF-");
        pdf.ShouldContain($"/Count {expectedPages}");
    }

    [Fact]
    public async Task F2_BE_12_etiquetas_validam_formato_quantidade_e_variacao()
    {
        var c = Owner();
        var id = await Create(c, new { type = "Product", name = "Etiqueta", price = 1m, unit = "UN" });

        var layout = await c.PostAsJsonAsync("/api/v1/catalog/labels", new { layout = "Gigante", lines = new[] { new { itemId = id, copies = 1 } } });
        (await layout.Content.ReadAsStringAsync()).ShouldContain("catalog.labels.invalid_layout");

        var copies = await c.PostAsJsonAsync("/api/v1/catalog/labels", new { layout = "A4Sheet", lines = new[] { new { itemId = id, copies = 0 } } });
        (await copies.Content.ReadAsStringAsync()).ShouldContain("catalog.labels.invalid_copies");

        var variant = await c.PostAsJsonAsync("/api/v1/catalog/labels", new { layout = "A4Sheet", lines = new[] { new { itemId = id, variantId = Guid.CreateVersion7(), copies = 1 } } });
        variant.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task RN_CAT_01_sku_e_codigo_de_barras_unicos_no_tenant()
    {
        var c = Owner();
        await Create(c, new { type = "Product", name = "A", sku = "X1", price = 1m, unit = "UN", barcodes = new[] { "789000" } });

        var dupSku = await c.PostAsJsonAsync(Items, new { type = "Product", name = "B", sku = "x1", price = 1m, unit = "UN" });
        dupSku.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await dupSku.Content.ReadAsStringAsync()).ShouldContain("catalog.item.sku_duplicated");

        var dupEan = await c.PostAsJsonAsync(Items, new { type = "Product", name = "C", sku = "X2", price = 1m, unit = "UN", barcodes = new[] { "789000" } });
        (await dupEan.Content.ReadAsStringAsync()).ShouldContain("catalog.item.barcode_duplicated");

        // Outro tenant pode usar o mesmo SKU.
        await Create(Owner(), new { type = "Product", name = "A", sku = "X1", price = 1m, unit = "UN" });
    }

    [Fact]
    public async Task CA_CAT_01_grade_de_variacoes_pela_api()
    {
        var c = Owner();
        var id = await Create(c, new { type = "Product", name = "Camiseta Básica", sku = "BASE", price = 59.9m, unit = "UN" });

        var grid = await c.PostAsJsonAsync($"{Items}/{id}/grid", new
        {
            attributes = new[] { new { attribute = "Tamanho", values = new[] { "P", "M", "G" } }, new { attribute = "Cor", values = new[] { "Azul", "Preto" } } },
        });
        grid.StatusCode.ShouldBe(HttpStatusCode.OK);
        var variants = await grid.Content.ReadFromJsonAsync<List<Variant>>();
        variants!.Count.ShouldBe(6);
        variants.Select(v => v.Sku).ShouldContain("BASE-P-AZU");

        var gg = variants.First();
        (await c.PutAsJsonAsync($"{Items}/{id}/variants/{gg.Id}", new { sku = gg.Sku, barcode = "1234567890", price = 64.9m, isActive = true })).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var item = await c.GetFromJsonAsync<Item>($"{Items}/{id}");
        item!.Variants.Single(v => v.Id == gg.Id).Price.ShouldBe(64.9m);

        // Depois de gravar e ler do banco, o rótulo mantém a ordem informada (Tamanho / Cor), não a do jsonb.
        item.Variants.Select(v => v.Label).ShouldContain("P / Azul");
        item.Variants.Select(v => v.Label).ShouldNotContain("Azul / P");
    }

    [Fact]
    public async Task Busca_sem_acento_por_partes_do_nome_e_por_codigo()
    {
        var c = Owner();
        await Create(c, new { type = "Product", name = "Açaí Tradicional 500ml", sku = "ACAI500", price = 20m, unit = "UN" });
        await Create(c, new { type = "Product", name = "Água Mineral", sku = "AGUA", price = 3m, unit = "UN", barcodes = new[] { "7891234000011" } });

        (await c.GetFromJsonAsync<Paged>($"{Items}?q=acai 500"))!.Items.Single().Sku.ShouldBe("ACAI500");
        (await c.GetFromJsonAsync<Paged>($"{Items}?q=TRADICIONAL"))!.TotalCount.ShouldBe(1);
        (await c.GetFromJsonAsync<Paged>($"{Items}?q=7891234000011"))!.Items.Single().Sku.ShouldBe("AGUA");
    }

    [Fact]
    public async Task CA_CAT_03_busca_por_aplicacao_veicular_e_codigo_oem()
    {
        var c = Owner();
        await Create(c, new
        {
            type = "Product",
            name = "Pastilha de freio dianteira",
            sku = "PF-100",
            price = 89.9m,
            unit = "JG".Length > 0 ? "UN" : "UN",
            vehicleApplications = new[] { new { make = "Volkswagen", model = "Gol", yearFrom = 2009, yearTo = 2016, engine = "1.0" } },
            crossReferences = new[] { "BOSCH 0986BB0123" },
        });
        await Create(c, new { type = "Product", name = "Pastilha de freio traseira", sku = "PF-200", price = 79.9m, unit = "UN", vehicleApplications = new[] { new { make = "Fiat", model = "Uno", yearFrom = 2010, yearTo = 2014 } } });

        (await c.GetFromJsonAsync<Paged>($"{Items}?q=pastilha freio gol"))!.Items.Single().Sku.ShouldBe("PF-100");
        (await c.GetFromJsonAsync<Paged>($"{Items}?make=volks&model=gol&year=2015"))!.Items.Single().Sku.ShouldBe("PF-100");
        (await c.GetFromJsonAsync<Paged>($"{Items}?make=volks&model=gol&year=2020"))!.TotalCount.ShouldBe(0);
        (await c.GetFromJsonAsync<Paged>($"{Items}?q=0986bb0123"))!.Items.Single().Sku.ShouldBe("PF-100"); // código parcial também encontra
        (await c.GetFromJsonAsync<Paged>($"{Items}?q=BOSCH0986BB0123"))!.Items.Single().Sku.ShouldBe("PF-100");
    }

    [Fact]
    public async Task CA_CAT_04_importacao_grava_validas_e_relata_invalidas()
    {
        var c = Owner();
        var csv = new StringBuilder("nome;sku;preco;unidade;categoria;codigo_barras;ncm\n");
        // Spec: 1.000 linhas com 3 inválidas → 997 itens e relatório das 3 linhas.
        for (var i = 1; i <= 997; i++)
        {
            csv.Append($"Produto {i};P{i:0000};{i},90;UN;Bebidas;;22021000\n");
        }

        csv.Append("Sem preço;P900;;UN;;;\n");
        csv.Append("Preço negativo;P901;-5;UN;;;\n");
        csv.Append("NCM ruim;P902;10;UN;;;123\n");

        var response = await c.PostAsJsonAsync($"{Items}/import", new { csv = csv.ToString() });
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var result = (await response.Content.ReadFromJsonAsync<ImportResult>())!;
        result.Created.ShouldBe(997);
        result.Errors.Count.ShouldBe(3);
        result.Errors.Select(e => e.Line).ShouldBe([999, 1000, 1001]);

        (await c.GetFromJsonAsync<Paged>($"{Items}?pageSize=200"))!.TotalCount.ShouldBe(997);
        (await c.GetFromJsonAsync<List<Dictionary<string, object>>>("/api/v1/catalog/categories"))!.Count.ShouldBe(1);

        // Reimportar atualiza pelo SKU em vez de duplicar.
        var again = await (await c.PostAsJsonAsync($"{Items}/import", new { csv = "nome;sku;preco\nProduto 1;P0001;99,00\n" })).Content.ReadFromJsonAsync<ImportResult>();
        again!.Updated.ShouldBe(1);
        again.Created.ShouldBe(0);
    }

    [Fact]
    public async Task Importacao_com_varias_categorias_novas()
    {
        var c = Owner();
        var csv = "nome;sku;preco;unidade;categoria\nAçaí 500ml;ACAI500;20,00;UN;Sobremesas\nÁgua Mineral;AGUA;3,50;UN;Bebidas\nSem preço;X;;UN;\n";
        var response = await c.PostAsJsonAsync($"{Items}/import", new { csv });
        var text = await response.Content.ReadAsStringAsync();
        response.StatusCode.ShouldBe(HttpStatusCode.OK, text);
        var result = System.Text.Json.JsonSerializer.Deserialize<ImportResult>(text, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))!;
        result.Created.ShouldBe(2);
        result.Errors.Single().Line.ShouldBe(4);
    }

    [Fact]
    public async Task RN_CAT_03_inativar_esconde_da_lista_padrao()
    {
        var c = Owner();
        var id = await Create(c, new { type = "Service", name = "Corte masculino", price = 45m, unit = "UN", service = new { durationMinutes = 30, bufferBeforeMinutes = 0, bufferAfterMinutes = 10, requiresDeposit = false, returnInDays = 20 } });
        (await c.PostAsync($"{Items}/{id}/deactivate", null)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await c.GetFromJsonAsync<Paged>(Items))!.TotalCount.ShouldBe(0);
        (await c.GetFromJsonAsync<Paged>($"{Items}?status=Inactive"))!.TotalCount.ShouldBe(1);
    }

    [Fact]
    public async Task Grupos_de_complementos_e_categorias()
    {
        var c = Owner();
        var group = await c.PostAsJsonAsync("/api/v1/catalog/modifier-groups", new
        {
            name = "Sabores",
            min = 1,
            max = 2,
            allowRepeat = false,
            pricing = "Highest",
            options = new[] { new { id = Guid.Empty, name = "Calabresa", price = 50m, available = true }, new { id = Guid.Empty, name = "Camarão", price = 70m, available = true } },
        });
        group.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await c.PostAsJsonAsync("/api/v1/catalog/modifier-groups", new { name = "Ruim", min = 3, max = 1, allowRepeat = false, pricing = "Sum", options = Array.Empty<object>() }))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        var pizzas = await (await c.PostAsJsonAsync("/api/v1/catalog/categories", new { name = "Pizzas", order = 1 })).Content.ReadFromJsonAsync<Guid>();
        (await c.PostAsJsonAsync("/api/v1/catalog/categories", new { name = "Doces", parentId = pizzas, order = 2 })).StatusCode.ShouldBe(HttpStatusCode.Created);
        (await c.PutAsJsonAsync($"/api/v1/catalog/categories/{pizzas}", new { name = "Pizzas", parentId = pizzas, order = 1, isActive = true })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }
}
