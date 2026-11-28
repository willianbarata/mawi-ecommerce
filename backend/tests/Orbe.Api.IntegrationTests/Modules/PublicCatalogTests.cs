using System.Net;
using System.Net.Http.Json;
using Orbe.Api.IntegrationTests.Infrastructure;

namespace Orbe.Api.IntegrationTests.Modules;

/// <summary>Catálogo público da loja virtual (F4-BE-02): tenant pelo host, só itens ativos do canal.</summary>
[Collection(ApiCollection.Name)]
public sealed class PublicCatalogTests(ApiFixture fixture)
{
    private sealed record Card(Guid Id, string Slug, string Name, decimal Price, decimal? CompareAtPrice, string? PromotionName, bool HasVariants, bool Available);

    private sealed record Paged(List<Card> Items, long TotalCount);

    private sealed record Category(Guid Id, string Name, int Products);

    private sealed record Variant(Guid Id, string Label, decimal Price, bool Available);

    private sealed record GridVariant(Guid Id, string Label);

    private sealed record Product(Guid Id, string Name, decimal Price, bool Available, string? CategoryName, Dictionary<string, List<string>> Options, List<Variant> Variants);

    private static async Task<Guid> Post(HttpClient c, string url, object body)
    {
        var r = await c.PostAsJsonAsync(url, body);
        r.IsSuccessStatusCode.ShouldBeTrue(await r.Content.ReadAsStringAsync());
        return await r.Content.ReadFromJsonAsync<Guid>();
    }

    private HttpRequestMessage Get(string url, string host)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Host = host;
        return request;
    }

    [Fact]
    public async Task F4_BE_02_vitrine_mostra_so_itens_ativos_do_canal_com_promocao_variacao_e_estoque()
    {
        var c = fixture.Factory.ClientFor(Guid.CreateVersion7(), "*");
        var domain = $"loja-{Guid.NewGuid():N}.orbe.test";
        (await c.PutAsJsonAsync("/api/v1/storefront", new { name = "Loja Teste", type = "Ecommerce", primaryDomain = domain })).EnsureSuccessStatusCode();

        var shirts = await Post(c, "/api/v1/catalog/categories", new { name = "Camisetas", order = 0, isActive = true });
        var shirt = await Post(c, "/api/v1/catalog/items", new { type = "Product", name = "Camiseta Online", sku = $"CO{Guid.NewGuid():N}"[..10], price = 100m, unit = "UN", categoryId = shirts, trackStock = true, channels = new[] { "ecommerce", "pos" } });
        var grid = await c.PostAsJsonAsync($"/api/v1/catalog/items/{shirt}/grid", new { attributes = new[] { new { attribute = "Tamanho", values = new[] { "G", "P", "M" } } } });
        var variants = (await grid.Content.ReadFromJsonAsync<List<GridVariant>>())!;
        (await c.PostAsJsonAsync("/api/v1/inventory/movements", new { itemId = shirt, variantId = variants.First(v => v.Label == "P").Id, kind = "InitialBalance", quantity = 3, unitCost = 30m })).EnsureSuccessStatusCode();
        await Post(c, "/api/v1/catalog/items", new { type = "Product", name = "Só no Balcão", price = 10m, unit = "UN", trackStock = false, channels = new[] { "pos" } });
        var inactive = await Post(c, "/api/v1/catalog/items", new { type = "Product", name = "Fora de Linha Online", price = 10m, unit = "UN", trackStock = false, channels = new[] { "ecommerce" } });
        (await c.PostAsync($"/api/v1/catalog/items/{inactive}/deactivate", null)).EnsureSuccessStatusCode();
        // Promoção por quantidade não pode "somar" as variações e produtos da vitrine como um carrinho.
        await Post(c, "/api/v1/catalog/promotions", new { name = "Leve 3 pague 2", kind = "BuyXPayY", buyQuantity = 3, payQuantity = 2, itemIds = new[] { shirt }, categoryIds = Array.Empty<Guid>(), channels = Array.Empty<string>(), daysOfWeek = Array.Empty<int>(), isActive = true });
        await Post(c, "/api/v1/catalog/promotions", new { name = "Semana da Camiseta", kind = "Percent", value = 20m, itemIds = new[] { shirt }, categoryIds = Array.Empty<Guid>(), channels = new[] { "ecommerce" }, daysOfWeek = Array.Empty<int>(), isActive = true });

        var anon = fixture.Factory.CreateClient();
        var page = (await (await anon.SendAsync(Get("/api/v1/public/catalog/products", domain))).Content.ReadFromJsonAsync<Paged>())!;
        var card = page.Items.ShouldHaveSingleItem();
        card.Name.ShouldBe("Camiseta Online");
        card.Price.ShouldBe(80m);
        card.CompareAtPrice.ShouldBe(100m);
        card.PromotionName.ShouldBe("Semana da Camiseta");
        card.HasVariants.ShouldBeTrue();
        card.Available.ShouldBeTrue();

        var categories = (await (await anon.SendAsync(Get("/api/v1/public/catalog/categories", domain))).Content.ReadFromJsonAsync<List<Category>>())!;
        categories.ShouldHaveSingleItem().Products.ShouldBe(1);

        var product = (await (await anon.SendAsync(Get($"/api/v1/public/catalog/products/{card.Slug}", domain))).Content.ReadFromJsonAsync<Product>())!;
        product.CategoryName.ShouldBe("Camisetas");
        product.Options["Tamanho"].ShouldBe(["P", "M", "G"]); // ordem natural dos tamanhos
        product.Variants.Single(v => v.Label == "P").Available.ShouldBeTrue();
        product.Variants.Single(v => v.Label == "G").Available.ShouldBeFalse(); // sem estoque
        product.Variants.ShouldAllBe(v => v.Price == 80m);

        // Item fora do canal ou inativo não abre pela URL.
        (await anon.SendAsync(Get($"/api/v1/public/catalog/products/{inactive}", domain))).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Sem_loja_identificada_pelo_host_responde_404()
    {
        var anon = fixture.Factory.CreateClient();
        (await anon.GetAsync("/api/v1/public/catalog/products")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await anon.SendAsync(Get("/api/v1/public/catalog/categories", "nao-existe.orbe.test"))).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Dominio_ja_usado_por_outra_empresa_e_recusado()
    {
        var domain = $"disputado-{Guid.NewGuid():N}.orbe.test";
        (await fixture.Factory.ClientFor(Guid.CreateVersion7(), "*").PutAsJsonAsync("/api/v1/storefront", new { name = "A", type = "Ecommerce", primaryDomain = domain })).EnsureSuccessStatusCode();
        var other = await fixture.Factory.ClientFor(Guid.CreateVersion7(), "*").PutAsJsonAsync("/api/v1/storefront", new { name = "B", type = "Ecommerce", primaryDomain = domain });
        other.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await other.Content.ReadAsStringAsync()).ShouldContain("storefront.domain_taken");
    }
}
