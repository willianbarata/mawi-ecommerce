using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Xml.Linq;
using Mawi.Api.IntegrationTests.Infrastructure;

namespace Mawi.Api.IntegrationTests.Modules;

/// <summary>F4-BE-09: lista de produtos lida pelo Google Merchant Center e pela Meta.</summary>
[Collection(ApiCollection.Name)]
public sealed class ProductFeedTests(ApiFixture fixture)
{
    private static readonly XNamespace G = "http://base.google.com/ns/1.0";

    [Fact]
    public async Task F4_BE_09_lista_traz_produtos_publicados_com_preco_foto_e_tamanhos()
    {
        var admin = fixture.Factory.ClientFor(Guid.CreateVersion7(), "*");
        var host = $"feed-{Guid.NewGuid():N}.mawi.test";
        (await admin.PutAsJsonAsync("/api/v1/storefront", new { name = "Loja Feed", type = "Ecommerce", primaryDomain = host })).EnsureSuccessStatusCode();
        var upload = await FilesEndpointTests.UploadAsync(admin, FilesEndpointTests.Png(300, 300), "tenis.png", "image/png");
        var image = (await upload.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid().ToString();

        async Task<Guid> Item(object body)
        {
            var r = await admin.PostAsJsonAsync("/api/v1/catalog/items", body);
            r.IsSuccessStatusCode.ShouldBeTrue(await r.Content.ReadAsStringAsync());
            return await r.Content.ReadFromJsonAsync<Guid>();
        }

        string[] store = ["ecommerce"];
        var tenis = await Item(new { type = "Product", name = "Tênis Rosa & Branco", price = 64.90m, unit = "UN", trackStock = false, channels = store, images = new[] { image } });
        (await admin.PostAsJsonAsync($"/api/v1/catalog/items/{tenis}/grid", new { attributes = new[] { new { attribute = "Tamanho", values = new[] { "19/20", "21/22" } } } })).EnsureSuccessStatusCode();
        var sandalia = await Item(new { type = "Product", name = "Sandália", price = 44.90m, unit = "UN", trackStock = true, channels = store, images = new[] { image }, barcodes = new[] { "7891000100103" } });
        await Item(new { type = "Product", name = "Sem foto", price = 10m, unit = "UN", trackStock = false, channels = store });
        await Item(new { type = "Product", name = "Só no caixa", price = 10m, unit = "UN", trackStock = false, channels = new[] { "pos" }, images = new[] { image } });

        var shopper = fixture.Factory.CreateClient();
        shopper.DefaultRequestHeaders.Add("X-Forwarded-Host", host);
        var response = await shopper.GetAsync("/api/v1/public/ecommerce/feeds/google-merchant.xml?ageGroup=kids&gender=invalido");
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var items = XDocument.Parse(await response.Content.ReadAsStringAsync()).Descendants("item").ToList();
        Func<XElement, string, string?> Tag = (e, name) => e.Element(G + name)?.Value;

        items.Count.ShouldBe(3);
        var sizes = items.Where(i => Tag(i, "item_group_id") == tenis.ToString()).ToList();
        sizes.Select(i => Tag(i, "size")).ShouldBe(["19/20", "21/22"], ignoreOrder: true);
        sizes.ShouldAllBe(i => Tag(i, "price") == "64.90 BRL" && Tag(i, "availability") == "in_stock" && Tag(i, "identifier_exists") == "no");
        items.ShouldAllBe(i => Tag(i, "age_group") == "kids" && Tag(i, "gender") == null);
        Tag(sizes[0], "title")!.ShouldStartWith("Tênis Rosa & Branco - ");
        Tag(sizes[0], "link")!.ShouldStartWith($"https://{host}/p/");
        Tag(sizes[0], "image_link").ShouldBe($"https://{host}/api/v1/public/catalog/images/{image}/large");

        var single = items.Single(i => Tag(i, "id") == sandalia.ToString());
        Tag(single, "availability").ShouldBe("out_of_stock");
        Tag(single, "gtin").ShouldBe("7891000100103");

        var csv = await shopper.GetStringAsync("/api/v1/public/ecommerce/feeds/meta-catalog.csv");
        csv.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length.ShouldBe(4);
        csv.ShouldContain("\"44.90 BRL\"");
    }

    [Fact]
    public async Task F4_BE_09_dominio_desconhecido_nao_tem_lista()
    {
        var shopper = fixture.Factory.CreateClient();
        shopper.DefaultRequestHeaders.Add("X-Forwarded-Host", "nao-existe.mawi.test");
        (await shopper.GetAsync("/api/v1/public/ecommerce/feeds/google-merchant.xml")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }
}
