using System.Net;
using System.Net.Http.Json;
using Orbe.Api.IntegrationTests.Infrastructure;

namespace Orbe.Api.IntegrationTests.Modules;

[Collection(ApiCollection.Name)]
public sealed class PricingEndpointTests(ApiFixture fixture)
{
    private const string Base = "/api/v1/catalog";

    private sealed record Line(Guid ItemId, string Name, decimal Quantity, decimal UnitPrice, decimal Discount, string? PromotionName, Guid? PriceListId, decimal Total);

    private sealed record Quote(List<Line> Lines, decimal Subtotal, decimal Discount, decimal Total, bool FreeShipping);

    private sealed record PromotionRow(Guid Id, string Name, string Kind, bool IsActive);

    private HttpClient Owner() => fixture.Factory.ClientFor(Guid.CreateVersion7(), "*");

    private static async Task<Guid> Created(HttpResponseMessage r)
    {
        r.StatusCode.ShouldBe(HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
        return await r.Content.ReadFromJsonAsync<Guid>();
    }

    public static async Task<Guid> Category(HttpClient c, string name) => await Created(await c.PostAsJsonAsync($"{Base}/categories", new { name }));

    public static async Task<Guid> Item(HttpClient c, string name, decimal price, Guid? categoryId = null) =>
        await Created(await c.PostAsJsonAsync($"{Base}/items", new { type = "Product", name, sku = $"P{Guid.NewGuid():N}"[..12], price, unit = "UN", categoryId }));

    private static async Task<Quote> QuoteOf(HttpClient c, object body)
    {
        var r = await c.PostAsJsonAsync($"{Base}/pricing/quote", body);
        r.StatusCode.ShouldBe(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<Quote>())!;
    }

    [Fact]
    public async Task CA_CAT_02_leve_3_pague_2_em_cervejas_pela_api()
    {
        var c = Owner();
        var beers = await Category(c, "Cervejas");
        var beer = await Item(c, "Cerveja Lata", 10m, beers);
        var chips = await Item(c, "Batata", 7m);
        await Created(await c.PostAsJsonAsync($"{Base}/promotions", new { name = "Leve 3 pague 2", kind = "BuyXPayY", value = 0, buyQuantity = 3, payQuantity = 2, categoryIds = new[] { beers } }));

        var quote = await QuoteOf(c, new { lines = new[] { new { itemId = beer, quantity = 3m }, new { itemId = chips, quantity = 1m } } });
        quote.Subtotal.ShouldBe(37m);
        quote.Discount.ShouldBe(10m);
        quote.Total.ShouldBe(27m);
        quote.Lines.Single(l => l.ItemId == beer).PromotionName.ShouldBe("Leve 3 pague 2");
        quote.Lines.Single(l => l.ItemId == chips).Discount.ShouldBe(0m);
    }

    [Fact]
    public async Task RN_CAT_02_tabela_por_segmento_e_quantidade_e_promocao_desativada_nao_vale()
    {
        var c = Owner();
        var oil = await Item(c, "Óleo 1L", 20m);
        await Created(await c.PostAsJsonAsync($"{Base}/price-lists", new
        {
            name = "Revenda",
            customerTag = "Revenda",
            entries = new[] { new { itemId = oil, minQuantity = 1m, price = 17m }, new { itemId = oil, minQuantity = 10m, price = 15m } },
        }));

        (await QuoteOf(c, new { lines = new[] { new { itemId = oil, quantity = 2m } } })).Total.ShouldBe(40m);
        (await QuoteOf(c, new { customerTags = new[] { "revenda" }, lines = new[] { new { itemId = oil, quantity = 2m } } })).Total.ShouldBe(34m);
        (await QuoteOf(c, new { customerTags = new[] { "revenda" }, lines = new[] { new { itemId = oil, quantity = 10m } } })).Total.ShouldBe(150m);

        var promo = await Created(await c.PostAsJsonAsync($"{Base}/promotions", new { name = "10% loja online", kind = "Percent", value = 10, channels = new[] { "ecommerce" } }));
        (await QuoteOf(c, new { channel = "ecommerce", lines = new[] { new { itemId = oil, quantity = 1m } } })).Discount.ShouldBe(2m);
        (await QuoteOf(c, new { channel = "pos", lines = new[] { new { itemId = oil, quantity = 1m } } })).Discount.ShouldBe(0m);

        (await c.PutAsJsonAsync($"{Base}/promotions/{promo}", new { name = "10% loja online", kind = "Percent", value = 10, channels = new[] { "ecommerce" }, isActive = false })).EnsureSuccessStatusCode();
        (await QuoteOf(c, new { channel = "ecommerce", lines = new[] { new { itemId = oil, quantity = 1m } } })).Discount.ShouldBe(0m);
        (await c.GetFromJsonAsync<List<PromotionRow>>($"{Base}/promotions"))!.ShouldHaveSingleItem().IsActive.ShouldBeFalse();
    }

    [Fact]
    public async Task Validacoes()
    {
        var c = Owner();
        (await c.PostAsJsonAsync($"{Base}/promotions", new { name = "x", kind = "Percent", value = 150 })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await c.PostAsJsonAsync($"{Base}/price-lists", new { name = "x", entries = new[] { new { itemId = Guid.CreateVersion7(), minQuantity = 1m, price = 1m } } })).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await c.GetAsync($"{Base}/promotions/{Guid.CreateVersion7()}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }
}
