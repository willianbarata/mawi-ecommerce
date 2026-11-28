using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Orbe.Api.IntegrationTests.Modules;

namespace Orbe.Api.IntegrationTests.TenantIsolation;

/// <summary>Cardápio digital, delivery e painel de pedidos (F5): a empresa B não lê nem altera nada da A.</summary>
public static class FoodserviceIsolationScenarios
{
    private const string Fs = "/api/v1/foodservice";
    private const string Secret = "Secreto A";

    private static Task Is404(HttpResponseMessage r)
    {
        r.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        return Task.CompletedTask;
    }

    private static async Task Ok(HttpResponseMessage r)
    {
        var body = await r.Content.ReadAsStringAsync();
        r.StatusCode.ShouldBe(HttpStatusCode.OK, body);
        body.ShouldNotContain(Secret);
        body.ShouldNotContain("11911112222");
    }

    private static async Task<string> Id(HttpResponseMessage r)
    {
        var body = await r.Content.ReadAsStringAsync();
        r.IsSuccessStatusCode.ShouldBeTrue(body);
        return JsonSerializer.Deserialize<JsonElement>(body).GetProperty("id").GetString()!;
    }

    private static async Task<string> Settings(HttpClient a)
    {
        (await a.PutAsJsonAsync($"{Fs}/settings", FoodSetup.Settings(alertPhone: "11911112222"))).EnsureSuccessStatusCode();
        return string.Empty;
    }

    private static async Task<string> Period(HttpClient a)
    {
        var category = await (await a.PostAsJsonAsync("/api/v1/catalog/categories", new { name = $"Categoria Secreto A {Guid.NewGuid():N}", order = 1 })).Content.ReadFromJsonAsync<JsonElement>();
        _ = category;
        return await Id(await a.PostAsJsonAsync($"{Fs}/menu-periods", new { name = "Período Secreto A", days = new[] { 1, 2 }, starts = "06:00", ends = "10:00", categoryIds = new[] { Guid.NewGuid() }, isActive = true }));
    }

    private static async Task<string> Area(HttpClient a) =>
        await Id(await a.PostAsJsonAsync($"{Fs}/delivery-areas", new { name = "Área Secreto A", kind = "District", fee = 5m, etaMinMinutes = 10, etaMaxMinutes = 20, districts = new[] { "Bairro Secreto A" }, isActive = true, sortOrder = 0 }));

    private static async Task<string> Courier(HttpClient a) =>
        await Id(await a.PostAsJsonAsync($"{Fs}/couriers", new { name = "Entregador Secreto A", phone = "11911112222", isActive = true }));

    /// <summary>Pedido do cardápio da empresa A (o token do usuário A resolve a empresa também na rota pública).</summary>
    private static async Task<string> Order(HttpClient a)
    {
        await Settings(a);
        var item = await (await a.PostAsJsonAsync("/api/v1/catalog/items", new { type = "Product", name = "Pizza Secreto A", price = 30m, unit = "UN", trackStock = false, channels = new[] { "menu" } })).Content.ReadFromJsonAsync<Guid>();
        var placed = await a.PostAsJsonAsync("/api/v1/public/menu/orders", new
        {
            type = "Pickup",
            lines = new[] { new { itemId = item, quantity = 1m } },
            customer = new { name = "Cliente Secreto A", phone = "11911112222" },
            paymentMethod = "CardOnDelivery",
            idempotencyKey = $"k-{Guid.NewGuid():N}",
        });
        placed.IsSuccessStatusCode.ShouldBeTrue(await placed.Content.ReadAsStringAsync());
        var list = await a.GetFromJsonAsync<List<JsonElement>>($"{Fs}/orders");
        return list!.Single().GetProperty("id").GetString()!;
    }

    private static readonly Func<HttpClient, Task<string>> Nothing = _ => Task.FromResult(string.Empty);

    public static IReadOnlyList<IsolationScenario> All { get; } =
    [
        new("GET", $"{Fs}/settings", Settings, (b, _) => b.GetAsync($"{Fs}/settings"), Ok),
        new("PUT", $"{Fs}/settings", Settings, (b, _) => b.PutAsJsonAsync($"{Fs}/settings", FoodSetup.Settings()), Ok),
        new("GET", $"{Fs}/operation", Settings, (b, _) => b.GetAsync($"{Fs}/operation"), Ok),
        new("PUT", $"{Fs}/operation", Settings, (b, _) => b.PutAsJsonAsync($"{Fs}/operation", new { storePaused = true, deliveryPaused = true }), Ok),

        new("GET", $"{Fs}/menu-periods", Period, (b, _) => b.GetAsync($"{Fs}/menu-periods"), Ok),
        new("POST", $"{Fs}/menu-periods", Nothing, (b, _) => b.PostAsJsonAsync($"{Fs}/menu-periods", new { name = "Período B", days = new[] { 1 }, starts = "06:00", ends = "10:00", categoryIds = new[] { Guid.NewGuid() }, isActive = true }), Ok),
        new("PUT", $"{Fs}/menu-periods/{{id:guid}}", Period, (b, id) => b.PutAsJsonAsync($"{Fs}/menu-periods/{id}", new { name = "Invasão", days = new[] { 1 }, starts = "06:00", ends = "10:00", categoryIds = new[] { Guid.NewGuid() }, isActive = true }), Is404),
        new("DELETE", $"{Fs}/menu-periods/{{id:guid}}", Period, (b, id) => b.DeleteAsync($"{Fs}/menu-periods/{id}"), Is404),

        new("GET", $"{Fs}/delivery-areas", Area, (b, _) => b.GetAsync($"{Fs}/delivery-areas"), Ok),
        new("POST", $"{Fs}/delivery-areas", Nothing, (b, _) => b.PostAsJsonAsync($"{Fs}/delivery-areas", new { name = "Área B", kind = "Radius", fee = 5m, etaMinMinutes = 10, etaMaxMinutes = 20, minKm = 0m, maxKm = 3m, isActive = true, sortOrder = 0 }), Ok),
        new("PUT", $"{Fs}/delivery-areas/{{id:guid}}", Area, (b, id) => b.PutAsJsonAsync($"{Fs}/delivery-areas/{id}", new { name = "Invasão", kind = "Radius", fee = 0m, etaMinMinutes = 1, etaMaxMinutes = 2, minKm = 0m, maxKm = 3m, isActive = true, sortOrder = 0 }), Is404),
        new("DELETE", $"{Fs}/delivery-areas/{{id:guid}}", Area, (b, id) => b.DeleteAsync($"{Fs}/delivery-areas/{id}"), Is404),

        new("GET", $"{Fs}/couriers", Courier, (b, _) => b.GetAsync($"{Fs}/couriers"), Ok),
        new("POST", $"{Fs}/couriers", Nothing, (b, _) => b.PostAsJsonAsync($"{Fs}/couriers", new { name = "Entregador B", phone = "11955554444", isActive = true }), Ok),
        new("PUT", $"{Fs}/couriers/{{id:guid}}", Courier, (b, id) => b.PutAsJsonAsync($"{Fs}/couriers/{id}", new { name = "Invasão", phone = "11955554444", isActive = false }), Is404),
        new("GET", $"{Fs}/couriers/{{id:guid}}/settlement", Courier, (b, id) => b.GetAsync($"{Fs}/couriers/{id}/settlement"), Is404),
        new("POST", $"{Fs}/couriers/{{id:guid}}/settle", Courier, (b, id) => b.PostAsJsonAsync($"{Fs}/couriers/{id}/settle", new { notes = "Invasão" }), Is404),
        new("GET", $"{Fs}/courier-settlements", Courier, (b, id) => b.GetAsync($"{Fs}/courier-settlements?courierId={id}"), Ok),

        new("GET", $"{Fs}/orders", Order, (b, _) => b.GetAsync($"{Fs}/orders?scope=day"), Ok),
        new("GET", $"{Fs}/orders/{{id:guid}}", Order, (b, id) => b.GetAsync($"{Fs}/orders/{id}"), Is404),
        new("POST", $"{Fs}/orders/{{id:guid}}/accept", Order, (b, id) => b.PostAsync($"{Fs}/orders/{id}/accept", null), Is404),
        new("POST", $"{Fs}/orders/{{id:guid}}/ready", Order, (b, id) => b.PostAsync($"{Fs}/orders/{id}/ready", null), Is404),
        new("POST", $"{Fs}/orders/{{id:guid}}/dispatch", Order, (b, id) => b.PostAsync($"{Fs}/orders/{id}/dispatch", null), Is404),
        new("POST", $"{Fs}/orders/{{id:guid}}/complete", Order, (b, id) => b.PostAsync($"{Fs}/orders/{id}/complete", null), Is404),
        new("POST", $"{Fs}/orders/{{id:guid}}/reject", Order, (b, id) => b.PostAsJsonAsync($"{Fs}/orders/{id}/reject", new { reason = "Invasão" }), Is404),
        new("POST", $"{Fs}/orders/{{id:guid}}/cancel", Order, (b, id) => b.PostAsJsonAsync($"{Fs}/orders/{id}/cancel", new { reason = "Invasão" }), Is404),
        new("POST", $"{Fs}/orders/{{id:guid}}/assign-courier", Order, (b, id) => b.PostAsJsonAsync($"{Fs}/orders/{id}/assign-courier", new { courierId = Guid.NewGuid() }), Is404),

        new("GET", $"{Fs}/my-deliveries/me", async a => { await Courier(a); return "sem-lista"; }, (b, _) => b.GetAsync($"{Fs}/my-deliveries/me"), Is404),
        new("GET", $"{Fs}/my-deliveries", async a => { await Order(a); return "sem-lista"; }, (b, _) => b.GetAsync($"{Fs}/my-deliveries"), Is404),
        new("POST", $"{Fs}/my-deliveries/{{id:guid}}/dispatch", Order, (b, id) => b.PostAsync($"{Fs}/my-deliveries/{id}/dispatch", null), Is404),
        new("POST", $"{Fs}/my-deliveries/{{id:guid}}/complete", Order, (b, id) => b.PostAsync($"{Fs}/my-deliveries/{id}/complete", null), Is404),
    ];
}
