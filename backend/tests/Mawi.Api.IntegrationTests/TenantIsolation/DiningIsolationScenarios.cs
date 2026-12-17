using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Mawi.Api.IntegrationTests.TenantIsolation;

/// <summary>Salão e cozinha (F8): a empresa B não vê, opera, cobra nem fecha mesas, comandas, praças e tickets da A.</summary>
public static class DiningIsolationScenarios
{
    private const string F = "/api/v1/foodservice";
    private const string Secret = "Secreto A";

    private static Task Is404(HttpResponseMessage r)
    {
        r.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        return Task.CompletedTask;
    }

    private static async Task Clean(HttpResponseMessage r)
    {
        var body = await r.Content.ReadAsStringAsync();
        r.IsSuccessStatusCode.ShouldBeTrue(body);
        body.ShouldNotContain(Secret);
    }

    private static async Task<JsonElement> Json(HttpResponseMessage r)
    {
        var body = await r.Content.ReadAsStringAsync();
        r.IsSuccessStatusCode.ShouldBeTrue(body);
        return JsonSerializer.Deserialize<JsonElement>(body);
    }

    private static async Task<string> Area(HttpClient a) => (await Json(await a.PostAsJsonAsync($"{F}/areas", new { name = $"Área {Secret}", order = 0 }))).GetProperty("id").GetString()!;

    private static async Task<string> Table(HttpClient a)
    {
        var area = await Area(a);
        return (await Json(await a.PostAsJsonAsync($"{F}/tables", new { areaId = Guid.Parse(area), number = "S1", seats = 4 }))).GetProperty("id").GetString()!;
    }

    private static async Task<Guid> MenuItem(HttpClient a) =>
        await (await a.PostAsJsonAsync("/api/v1/catalog/items", new { type = "Product", name = $"Prato {Secret}", price = 50m, unit = "UN", trackStock = false, channels = new[] { "menu" } })).Content.ReadFromJsonAsync<Guid>();

    private static async Task<string> Station(HttpClient a) =>
        (await Json(await a.PostAsJsonAsync($"{F}/stations", new { name = $"Praça {Secret}", isDefault = true, showOnKds = true }))).GetProperty("id").GetString()!;

    /// <summary>Conta aberta na mesa da A com um item enviado (gera ticket) e um pagamento: devolve "tab|item|payment|ticket".</summary>
    private static async Task<string> Tab(HttpClient a)
    {
        await Station(a);
        var table = await Table(a);
        var item = await MenuItem(a);
        var tab = await Json(await a.PostAsJsonAsync($"{F}/tabs", new { tableId = Guid.Parse(table), people = 2, customerName = $"Cliente {Secret}" }));
        var tabId = tab.GetProperty("id").GetString()!;
        var withItem = await Json(await a.PostAsJsonAsync($"{F}/tabs/{tabId}/items", new { items = new[] { new { clientId = Guid.NewGuid(), itemId = item, quantity = 1m, notes = $"Obs {Secret}" } }, send = true }));
        var itemId = withItem.GetProperty("items")[0].GetProperty("id").GetString()!;
        var paid = await Json(await a.PostAsJsonAsync($"{F}/tabs/{tabId}/payments", new { method = "Pix", amount = 10m }));
        var payment = paid.GetProperty("payments")[0].GetProperty("id").GetString()!;
        var ticket = (await Json(await a.GetAsync($"{F}/kds/tickets")))[0].GetProperty("id").GetString()!;
        return $"{tabId}|{itemId}|{payment}|{ticket}";
    }

    private static string P(string ids, int i) => ids.Split('|')[i];

    private static string Day(int days) => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-3)).AddDays(days).ToString("yyyy-MM-dd");

    private static async Task<string> PreorderProduct(HttpClient a)
    {
        var item = await MenuItem(a);
        (await a.PostAsJsonAsync($"{F}/preorder-products", new { itemId = item, leadTimeHours = 0, dailyCapacity = 0, depositPercent = 50m })).EnsureSuccessStatusCode();
        var list = await Json(await a.GetAsync($"{F}/preorder-products"));
        return $"{list[0].GetProperty("id").GetString()}|{item}";
    }

    /// <summary>Encomenda da A para daqui a 5 dias: devolve o id.</summary>
    private static async Task<string> Preorder(HttpClient a)
    {
        var ids = await PreorderProduct(a);
        var created = await Json(await a.PostAsJsonAsync($"{F}/preorders", new
        {
            customerName = $"Cliente {Secret}", customerPhone = "11988887777", readyDate = Day(5), readyTime = (string?)null, notes = $"Obs {Secret}",
            items = new[] { new { clientId = Guid.NewGuid(), itemId = Guid.Parse(P(ids, 1)), quantity = 1m } },
        }));
        return created.GetProperty("id").GetString()!;
    }

    /// <summary>Ficha técnica da A: devolve "receita|prato|insumo".</summary>
    private static async Task<string> RecipeA(HttpClient a)
    {
        var dish = await MenuItem(a);
        var cheese = await (await a.PostAsJsonAsync("/api/v1/catalog/items", new { type = "Ingredient", name = $"Insumo {Secret}", price = 0m, costPrice = 10m, unit = "KG", trackStock = true })).Content.ReadFromJsonAsync<Guid>();
        var recipe = await Json(await a.PutAsJsonAsync($"{F}/recipes", new { itemId = dish, variantId = (Guid?)null, yield = 1m, notes = $"Ficha {Secret}", deductStock = true, ingredients = new[] { new { itemId = cheese, quantity = 0.2m, lossPercent = 0m } } }));
        return $"{recipe.GetProperty("id").GetString()}|{dish}|{cheese}";
    }

    private static readonly Func<HttpClient, Task<string>> Nothing = _ => Task.FromResult(string.Empty);

    private static object Item(Guid itemId) => new { clientId = Guid.NewGuid(), itemId, quantity = 1m };

    public static IReadOnlyList<IsolationScenario> All { get; } =
    [
        new("GET", $"{F}/dining/settings", async a =>
        {
            (await a.PutAsJsonAsync($"{F}/dining/settings", new { serviceFeePercent = 12.5m, couvertPerPerson = 7m, approveQrOrders = true, kdsWarnMinutes = 9, kdsLateMinutes = 19 })).EnsureSuccessStatusCode();
            return string.Empty;
        }, (b, _) => b.GetAsync($"{F}/dining/settings"), async r => (await Json(r)).GetProperty("serviceFeePercent").GetDecimal().ShouldBe(10m)),
        new("PUT", $"{F}/dining/settings", Nothing, (b, _) => b.PutAsJsonAsync($"{F}/dining/settings", new { serviceFeePercent = 0m, couvertPerPerson = 0m, approveQrOrders = false, kdsWarnMinutes = 5, kdsLateMinutes = 15 }), Clean),

        new("GET", $"{F}/areas", Area, (b, _) => b.GetAsync($"{F}/areas"), Clean),
        new("POST", $"{F}/areas", Nothing, (b, _) => b.PostAsJsonAsync($"{F}/areas", new { name = "Área B", order = 0 }), Clean),
        new("PUT", $"{F}/areas/{{id:guid}}", Area, (b, id) => b.PutAsJsonAsync($"{F}/areas/{id}", new { name = "Invasão", order = 0 }), Is404),
        new("DELETE", $"{F}/areas/{{id:guid}}", Area, (b, id) => b.DeleteAsync($"{F}/areas/{id}"), Is404),

        new("GET", $"{F}/tables", Table, (b, _) => b.GetAsync($"{F}/tables"), Clean),
        new("POST", $"{F}/tables", Area, (b, area) => b.PostAsJsonAsync($"{F}/tables", new { areaId = Guid.Parse(area), number = "B1", seats = 2 }), Is404),
        new("PUT", $"{F}/tables/{{id:guid}}", Table, async (b, id) =>
        {
            var area = (await Json(await b.PostAsJsonAsync($"{F}/areas", new { name = "Área B", order = 0 }))).GetProperty("id").GetGuid();
            return await b.PutAsJsonAsync($"{F}/tables/{id}", new { areaId = area, number = "Invasão", seats = 2 });
        }, Is404),
        new("DELETE", $"{F}/tables/{{id:guid}}", Table, (b, id) => b.DeleteAsync($"{F}/tables/{id}"), Is404),
        new("POST", $"{F}/tables/{{id:guid}}/qr", Table, (b, id) => b.PostAsync($"{F}/tables/{id}/qr", null), Is404),
        new("POST", $"{F}/tables/{{id:guid}}/attend", Table, (b, id) => b.PostAsync($"{F}/tables/{id}/attend", null), Is404),

        new("GET", $"{F}/waiter/menu", async a => (await MenuItem(a)).ToString(), (b, _) => b.GetAsync($"{F}/waiter/menu"), Clean),
        new("GET", $"{F}/tabs", Tab, (b, _) => b.GetAsync($"{F}/tabs"), Clean),
        new("POST", $"{F}/tabs", Table, (b, table) => b.PostAsJsonAsync($"{F}/tabs", new { tableId = Guid.Parse(table), people = 1 }), Is404),
        new("GET", $"{F}/tabs/{{id:guid}}", Tab, (b, ids) => b.GetAsync($"{F}/tabs/{P(ids, 0)}"), Is404),
        new("POST", $"{F}/tabs/{{id:guid}}/items", Tab, async (b, ids) => await b.PostAsJsonAsync($"{F}/tabs/{P(ids, 0)}/items", new { items = new[] { Item(await MenuItem(b)) }, send = true }), Is404),
        new("POST", $"{F}/tabs/{{id:guid}}/send", Tab, (b, ids) => b.PostAsync($"{F}/tabs/{P(ids, 0)}/send", null), Is404),
        new("POST", $"{F}/tabs/{{id:guid}}/approve", Tab, (b, ids) => b.PostAsync($"{F}/tabs/{P(ids, 0)}/approve", null), Is404),
        new("POST", $"{F}/tabs/{{id:guid}}/items/{{itemId:guid}}/cancel", Tab, (b, ids) => b.PostAsJsonAsync($"{F}/tabs/{P(ids, 0)}/items/{P(ids, 1)}/cancel", new { reason = "Invasão" }), Is404),
        new("POST", $"{F}/tabs/{{id:guid}}/transfer", Tab, async (b, ids) =>
        {
            var table = await Table(b);
            return await b.PostAsJsonAsync($"{F}/tabs/{P(ids, 0)}/transfer", new { tableId = Guid.Parse(table), itemIds = (Guid[]?)null });
        }, Is404),
        new("POST", $"{F}/tabs/{{id:guid}}/merge", Tab, async (b, ids) =>
        {
            // B tenta puxar a conta da A para dentro de uma conta sua.
            var table = await Table(b);
            var mine = (await Json(await b.PostAsJsonAsync($"{F}/tabs", new { tableId = Guid.Parse(table), people = 1 }))).GetProperty("id").GetString();
            return await b.PostAsJsonAsync($"{F}/tabs/{mine}/merge", new { otherTabId = Guid.Parse(P(ids, 0)) });
        }, Is404),
        new("POST", $"{F}/tabs/{{id:guid}}/request-bill", Tab, (b, ids) => b.PostAsync($"{F}/tabs/{P(ids, 0)}/request-bill", null), Is404),
        new("PUT", $"{F}/tabs/{{id:guid}}", Tab, (b, ids) => b.PutAsJsonAsync($"{F}/tabs/{P(ids, 0)}", new { people = 9, serviceFeeRemoved = true }), Is404),
        new("POST", $"{F}/tabs/{{id:guid}}/payments", Tab, (b, ids) => b.PostAsJsonAsync($"{F}/tabs/{P(ids, 0)}/payments", new { method = "Cash", amount = 1m }), Is404),
        new("DELETE", $"{F}/tabs/{{id:guid}}/payments/{{paymentId:guid}}", Tab, (b, ids) => b.DeleteAsync($"{F}/tabs/{P(ids, 0)}/payments/{P(ids, 2)}"), Is404),
        new("POST", $"{F}/tabs/{{id:guid}}/close", Tab, (b, ids) => b.PostAsync($"{F}/tabs/{P(ids, 0)}/close", null), Is404),
        new("POST", $"{F}/tabs/{{id:guid}}/cancel", Tab, (b, ids) => b.PostAsync($"{F}/tabs/{P(ids, 0)}/cancel", null), Is404),

        new("GET", $"{F}/stations", Station, (b, _) => b.GetAsync($"{F}/stations"), Clean),
        new("POST", $"{F}/stations", Nothing, (b, _) => b.PostAsJsonAsync($"{F}/stations", new { name = "Praça B", isDefault = true, showOnKds = true }), Clean),
        new("PUT", $"{F}/stations/{{id:guid}}", Station, (b, id) => b.PutAsJsonAsync($"{F}/stations/{id}", new { name = "Invasão", isDefault = true, showOnKds = true }), Is404),
        new("DELETE", $"{F}/stations/{{id:guid}}", Station, (b, id) => b.DeleteAsync($"{F}/stations/{id}"), Is404),

        new("GET", $"{F}/kds/tickets", Tab, (b, _) => b.GetAsync($"{F}/kds/tickets?includeDone=true"), Clean),
        new("POST", $"{F}/kds/tickets/{{id:guid}}/status", Tab, (b, ids) => b.PostAsJsonAsync($"{F}/kds/tickets/{P(ids, 3)}/status", new { status = "Ready" }), Is404),
        new("GET", $"{F}/preorder-products", PreorderProduct, (b, _) => b.GetAsync($"{F}/preorder-products"), Clean),
        new("POST", $"{F}/preorder-products", PreorderProduct, (b, ids) => b.PostAsJsonAsync($"{F}/preorder-products", new { itemId = Guid.Parse(P(ids, 1)), leadTimeHours = 0, dailyCapacity = 0, depositPercent = 0m }), r =>
        {
            r.StatusCode.ShouldBe(HttpStatusCode.BadRequest); // o item da A não existe no cardápio da B
            return Task.CompletedTask;
        }),
        new("PUT", $"{F}/preorder-products/{{id:guid}}", PreorderProduct, (b, ids) => b.PutAsJsonAsync($"{F}/preorder-products/{P(ids, 0)}", new { itemId = Guid.Parse(P(ids, 1)), leadTimeHours = 1, dailyCapacity = 1, depositPercent = 0m }), r =>
        {
            r.IsSuccessStatusCode.ShouldBeFalse();
            return Task.CompletedTask;
        }),
        new("DELETE", $"{F}/preorder-products/{{id:guid}}", PreorderProduct, (b, ids) => b.DeleteAsync($"{F}/preorder-products/{P(ids, 0)}"), Is404),
        new("GET", $"{F}/preorders", Preorder, (b, _) => b.GetAsync($"{F}/preorders?from={Day(0)}&to={Day(10)}"), Clean),
        new("POST", $"{F}/preorders", PreorderProduct, (b, ids) => b.PostAsJsonAsync($"{F}/preorders", new { customerName = "B", customerPhone = "11977776666", readyDate = Day(5), items = new[] { new { clientId = Guid.NewGuid(), itemId = Guid.Parse(P(ids, 1)), quantity = 1m } } }), r =>
        {
            r.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
            return Task.CompletedTask;
        }),
        new("POST", $"{F}/preorders/{{id:guid}}/payments", Preorder, (b, id) => b.PostAsJsonAsync($"{F}/preorders/{id}/payments", new { method = "Pix", amount = 1m }), Is404),
        new("POST", $"{F}/preorders/{{id:guid}}/status", Preorder, (b, id) => b.PostAsJsonAsync($"{F}/preorders/{id}/status", new { status = "Canceled" }), Is404),
        new("GET", $"{F}/production-plan", Preorder, (b, _) => b.GetAsync($"{F}/production-plan?date={Day(5)}"), Clean),
        new("GET", $"{F}/recipes", RecipeA, (b, _) => b.GetAsync($"{F}/recipes"), Clean),
        new("PUT", $"{F}/recipes", RecipeA, (b, ids) => b.PutAsJsonAsync($"{F}/recipes", new { itemId = Guid.Parse(P(ids, 1)), yield = 1m, deductStock = true, ingredients = new[] { new { itemId = Guid.Parse(P(ids, 2)), quantity = 1m, lossPercent = 0m } } }), Is404),
        new("DELETE", $"{F}/recipes/{{id:guid}}", RecipeA, (b, ids) => b.DeleteAsync($"{F}/recipes/{P(ids, 0)}"), Is404),
        new("GET", $"{F}/cmv", RecipeA, (b, _) => b.GetAsync($"{F}/cmv?from={Day(-1)}&to={Day(1)}"), async r => (await Json(r)).GetProperty("orders").GetInt32().ShouldBe(0)),
    ];
}
