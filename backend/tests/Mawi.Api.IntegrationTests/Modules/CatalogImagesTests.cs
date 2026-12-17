using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Mawi.Api.IntegrationTests.Infrastructure;

namespace Mawi.Api.IntegrationTests.Modules;

[Collection(ApiCollection.Name)]
public sealed class CatalogImagesTests(ApiFixture fixture)
{
    private sealed record Image(string Ref, Uri? Thumb, Uri? Medium, Uri? Large);

    private sealed record Item(Guid Id, List<string> Images, List<Image> Gallery);

    private sealed record Summary(Guid Id, string? Image);

    private sealed record Paged(List<Summary> Items);

    private static async Task<string> Upload(HttpClient c)
    {
        var r = await FilesEndpointTests.UploadAsync(c, FilesEndpointTests.Png(900, 900), "foto.png", "image/png");
        r.EnsureSuccessStatusCode();
        return (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetString()!;
    }

    private static object Body(string name, params string[] images) => new { type = "Product", name, sku = $"I{Guid.NewGuid():N}"[..12], price = 10m, unit = "UN", images };

    [Fact]
    public async Task RN_CAT_05_item_guarda_o_arquivo_e_devolve_as_tres_versoes()
    {
        var c = fixture.Factory.ClientFor(Guid.CreateVersion7(), "*");
        var file = await Upload(c);
        var r = await c.PostAsJsonAsync("/api/v1/catalog/items", Body("Camiseta com foto", file, "https://cdn.exemplo.com/extra.jpg"));
        r.StatusCode.ShouldBe(HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
        var id = await r.Content.ReadFromJsonAsync<Guid>();

        var item = await c.GetFromJsonAsync<Item>($"/api/v1/catalog/items/{id}");
        item!.Images.ShouldBe([file, "https://cdn.exemplo.com/extra.jpg"]);
        item.Gallery.Count.ShouldBe(2);
        item.Gallery[0].Thumb!.ToString().ShouldEndWith("/thumb.webp");
        item.Gallery[0].Large!.ToString().ShouldEndWith("/large.webp");
        item.Gallery[1].Medium.ShouldBe(new Uri("https://cdn.exemplo.com/extra.jpg"));

        var list = await c.GetFromJsonAsync<Paged>("/api/v1/catalog/items?q=camiseta");
        list!.Items.Single().Image.ShouldEndWith("/thumb.webp");
    }

    [Fact]
    public async Task Recusa_arquivo_de_outro_tenant_e_valor_invalido()
    {
        var a = fixture.Factory.ClientFor(Guid.CreateVersion7(), "*");
        var b = fixture.Factory.ClientFor(Guid.CreateVersion7(), "*");
        var fileOfA = await Upload(a);

        var stolen = await b.PostAsJsonAsync("/api/v1/catalog/items", Body("Invasor", fileOfA));
        stolen.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await stolen.Content.ReadAsStringAsync()).ShouldContain("catalog.invalid_image");
        (await b.PostAsJsonAsync("/api/v1/catalog/items", Body("Lixo", "javascript:alert(1)"))).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }
}
