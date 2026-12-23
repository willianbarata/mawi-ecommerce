using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Mawi.Api.IntegrationTests.Infrastructure;

namespace Mawi.Api.IntegrationTests.Modules;

/// <summary>SPEC-CAT-001 contra o banco de verdade. As regras linha a linha estão em ItemImportTests (unidade).</summary>
[Collection(ApiCollection.Name)]
public sealed class CatalogImportTests(ApiFixture fixture)
{
    private const string Items = "/api/v1/catalog/items";
    private const string Header = "sku;nome;descricao;preco;custo;categoria;tamanho;cor;estoque;codigo_barras;fotos\n";
    private const string Sandal = Header + "MB05;Sandália;;44,90;20;Sandálias;19/20;;2;;\nMB05;Sandália;;44,90;20;Sandálias;23/24;;1;;\n";

    private HttpClient Client(Guid tenant, params string[] permissions) => fixture.Factory.ClientFor(tenant, permissions);

    private static async Task<JsonElement> Import(HttpClient c, object body)
    {
        var r = await c.PostAsJsonAsync($"{Items}/import", body);
        var text = await r.Content.ReadAsStringAsync();
        r.StatusCode.ShouldBe(HttpStatusCode.OK, text);
        return JsonDocument.Parse(text).RootElement;
    }

    private static async Task<JsonElement> Json(HttpClient c, string url) => await c.GetFromJsonAsync<JsonElement>(url);

    private static async Task<JsonElement> Only(HttpClient c)
    {
        var list = (await Json(c, Items)).GetProperty("items");
        list.GetArrayLength().ShouldBe(1);
        return await Json(c, $"{Items}/{list[0].GetProperty("id").GetString()}");
    }

    private static async Task<List<decimal>> Balances(HttpClient c) =>
        (await Json(c, "/api/v1/inventory/stock?pageSize=100")).GetProperty("items").EnumerateArray().Select(s => s.GetProperty("onHand").GetDecimal()).Order().ToList();

    [Fact]
    public async Task CA_CAT_05_CA_CAT_09_grava_tamanhos_e_saldo_e_reimportar_nao_repete()
    {
        var c = Client(Guid.CreateVersion7(), "*");

        var first = await Import(c, new { csv = Sandal });
        first.GetProperty("created").GetInt32().ShouldBe(1);
        first.GetProperty("variants").GetInt32().ShouldBe(2);
        first.GetProperty("stockUnits").GetDecimal().ShouldBe(3);
        (await Only(c)).GetProperty("variants").EnumerateArray().Select(v => v.GetProperty("sku").GetString()).ShouldBe(["MB05-19-20", "MB05-23-24"], ignoreOrder: true);
        (await Balances(c)).ShouldBe([1m, 2m]);

        // Nome e preço novos são gravados de verdade, o tamanho novo entra e o saldo antigo fica como está.
        var again = await Import(c, new { csv = Sandal.Replace("Sandália;", "Sandália nova;").Replace("44,90", "49,90") + "MB05;Sandália nova;;49,90;20;Sandálias;25/26;;7;;\n" });
        again.GetProperty("updated").GetInt32().ShouldBe(1);
        again.GetProperty("stockUnits").GetDecimal().ShouldBe(7);
        again.GetProperty("warnings").GetArrayLength().ShouldBe(2);
        var item = await Only(c);
        item.GetProperty("name").GetString().ShouldBe("Sandália nova");
        item.GetProperty("price").GetDecimal().ShouldBe(49.90m);
        item.GetProperty("variants").GetArrayLength().ShouldBe(3);
        (await Balances(c)).ShouldBe([1m, 2m, 7m]);
    }

    [Fact]
    public async Task CA_CAT_07_previa_nao_grava_nada()
    {
        var c = Client(Guid.CreateVersion7(), "*");

        var r = await Import(c, new { csv = Sandal, dryRun = true });

        r.GetProperty("items")[0].GetProperty("variants").GetArrayLength().ShouldBe(2);
        (await Json(c, Items)).GetProperty("items").GetArrayLength().ShouldBe(0);
        (await Json(c, "/api/v1/catalog/categories")).ToString().ShouldNotContain("Sandálias");
        (await Balances(c)).ShouldBeEmpty();
    }

    [Fact]
    public async Task CA_CAT_08_modelo_com_erro_fica_de_fora_e_os_outros_entram()
    {
        var c = Client(Guid.CreateVersion7(), "*");

        var r = await Import(c, new { csv = Sandal + "X;Erro;;10;;;P;;1;;\nX;Erro;;abc;;;M;;1;;\n" });

        r.GetProperty("errors")[0].GetProperty("line").GetInt32().ShouldBe(5);
        (await Only(c)).GetProperty("sku").GetString().ShouldBe("MB05");
    }

    [Fact]
    public async Task CA_CAT_11_CA_CAT_14_fotos_na_ordem_e_foto_de_outra_empresa_recusada()
    {
        var a = Client(Guid.CreateVersion7(), "*");
        var b = Client(Guid.CreateVersion7(), "*");
        var (one, two) = (await Upload(a), await Upload(a));
        var csv = Header + "F1;Com foto;;10;;;;;;;um.png|faltou.png|dois.png\n";

        var r = await Import(a, new { csv, images = new Dictionary<string, string> { ["DOIS.png"] = two, ["um.png"] = one } });
        r.GetProperty("warnings")[0].GetProperty("message").GetString()!.ShouldContain("faltou.png");
        (await Only(a)).GetProperty("images").EnumerateArray().Select(i => i.GetString()).ShouldBe([one, two]);

        var stolen = await Import(b, new { csv, images = new Dictionary<string, string> { ["um.png"] = one } });
        stolen.GetProperty("created").GetInt32().ShouldBe(0);
        stolen.GetProperty("errors").GetArrayLength().ShouldBe(1);
        stolen.ToString().ShouldNotContain(one);
    }

    [Fact]
    public async Task CA_CAT_15_sem_permissao_de_estoque_recebe_403_e_nada_e_gravado()
    {
        var tenant = Guid.CreateVersion7();
        var c = Client(tenant, "catalog.items.read", "catalog.items.write");

        (await c.PostAsJsonAsync($"{Items}/import", new { csv = Sandal })).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        (await Json(c, Items)).GetProperty("items").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task CA_CAT_16_arquivo_da_mawi_baby()
    {
        var c = Client(Guid.CreateVersion7(), "*");
        using var stream = typeof(CatalogImportTests).Assembly.GetManifestResourceStream("mawi-baby.csv")!;
        using var reader = new StreamReader(stream);

        var r = await Import(c, new { csv = await reader.ReadToEndAsync() });

        r.GetProperty("errors").GetArrayLength().ShouldBe(0);
        r.GetProperty("created").GetInt32().ShouldBe(35);
        r.GetProperty("variants").GetInt32().ShouldBe(48);
        var balances = await Balances(c);
        (balances.Count, balances.Sum()).ShouldBe((48, 67m));
    }

    private static async Task<string> Upload(HttpClient c)
    {
        var r = await FilesEndpointTests.UploadAsync(c, FilesEndpointTests.Png(300, 300), "foto.png", "image/png");
        r.EnsureSuccessStatusCode();
        return (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetString()!;
    }
}
