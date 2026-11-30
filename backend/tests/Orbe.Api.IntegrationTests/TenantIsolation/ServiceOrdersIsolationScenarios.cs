using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Orbe.Api.IntegrationTests.TenantIsolation;

/// <summary>Ordem de Serviço (F10): a empresa B não vê, orça, aprova, executa, entrega nem cancela OS da A.</summary>
public static class ServiceOrdersIsolationScenarios
{
    private const string S = "/api/v1/service-orders";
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

    private static string P(string ids, int i) => ids.Split('|')[i];

    private static async Task<string> Type(HttpClient a) =>
        (await Json(await a.PostAsJsonAsync($"{S}/types", new { name = $"Tipo {Secret}", requiresApproval = true, defaultDueDays = 2, warrantyDays = 90 }))).GetProperty("id").GetString()!;

    /// <summary>OS da A com um item: "os|cliente|itemDaOs|tipo".</summary>
    private static async Task<string> Order(HttpClient a)
    {
        var type = await Type(a);
        var item = await (await a.PostAsJsonAsync("/api/v1/catalog/items", new { name = $"Troca de tela {Secret}", type = "Service", unit = "UN", price = 300m, trackStock = false, channels = new[] { "serviceorders" } })).Content.ReadFromJsonAsync<Guid>();
        var os = await Json(await a.PostAsJsonAsync(S, new { typeId = Guid.Parse(type), customerName = $"Cliente {Secret}", customerPhone = "11988887777", report = $"Relato {Secret}" }));
        var id = os.GetProperty("id").GetString()!;
        var withItem = await Json(await a.PostAsJsonAsync($"{S}/{id}/items", new { itemId = item, quantity = 1m }));
        return $"{id}|{os.GetProperty("customerId").GetString()}|{withItem.GetProperty("items")[0].GetProperty("id").GetString()}|{type}";
    }

    private static readonly Func<HttpClient, Task<string>> Nothing = _ => Task.FromResult(string.Empty);

    public static IReadOnlyList<IsolationScenario> All { get; } =
    [
        new("GET", $"{S}/types", async a => await Type(a), (b, _) => b.GetAsync($"{S}/types"), Clean),
        new("POST", $"{S}/types", Nothing, (b, _) => b.PostAsJsonAsync($"{S}/types", new { name = "Tipo B", requiresApproval = false, defaultDueDays = 1, warrantyDays = 30 }), Clean),
        new("PUT", $"{S}/types/{{id:guid}}", Type, (b, id) => b.PutAsJsonAsync($"{S}/types/{id}", new { name = "Invasão", requiresApproval = false, defaultDueDays = 1, warrantyDays = 1, isActive = false }), Is404),
        new("GET", $"{S}/", Order, (b, _) => b.GetAsync($"{S}?q=Cliente"), Clean),
        new("POST", $"{S}/", Order, async (b, ids) =>
        {
            // Cliente e tipo da A não existem para a B.
            var withCustomer = await b.PostAsJsonAsync(S, new { customerId = Guid.Parse(P(ids, 1)), report = "Invasão" });
            withCustomer.StatusCode.ShouldBe(HttpStatusCode.NotFound);
            return await b.PostAsJsonAsync(S, new { typeId = Guid.Parse(P(ids, 3)), customerName = "B", customerPhone = "11977776666", report = "Invasão" });
        }, Is404),
        new("GET", $"{S}/{{id:guid}}", Order, (b, ids) => b.GetAsync($"{S}/{P(ids, 0)}"), Is404),
        new("PUT", $"{S}/{{id:guid}}", Order, (b, ids) => b.PutAsJsonAsync($"{S}/{P(ids, 0)}", new { diagnosis = "Invasão" }), Is404),
        new("POST", $"{S}/{{id:guid}}/stage", Order, (b, ids) => b.PostAsJsonAsync($"{S}/{P(ids, 0)}/stage", new { status = "Diagnosing" }), Is404),
        new("POST", $"{S}/{{id:guid}}/items", Order, (b, ids) => b.PostAsJsonAsync($"{S}/{P(ids, 0)}/items", new { itemId = Guid.NewGuid(), quantity = 1m }), Is404),
        new("DELETE", $"{S}/{{id:guid}}/items/{{itemId:guid}}", Order, (b, ids) => b.DeleteAsync($"{S}/{P(ids, 0)}/items/{P(ids, 2)}"), Is404),
        new("POST", $"{S}/{{id:guid}}/items/{{itemId:guid}}/apply", Order, (b, ids) => b.PostAsync($"{S}/{P(ids, 0)}/items/{P(ids, 2)}/apply", null), Is404),
        new("POST", $"{S}/{{id:guid}}/quote", Order, (b, ids) => b.PostAsync($"{S}/{P(ids, 0)}/quote", null), Is404),
        new("POST", $"{S}/{{id:guid}}/decision", Order, (b, ids) => b.PostAsJsonAsync($"{S}/{P(ids, 0)}/decision", new { approvedItemIds = new[] { Guid.Parse(P(ids, 2)) }, approvedBy = "Invasor" }), Is404),
        new("POST", $"{S}/{{id:guid}}/deliver", Order, (b, ids) => b.PostAsJsonAsync($"{S}/{P(ids, 0)}/deliver", new { payments = Array.Empty<object>() }), Is404),
        new("POST", $"{S}/{{id:guid}}/close", Order, (b, ids) => b.PostAsync($"{S}/{P(ids, 0)}/close", null), Is404),
        new("POST", $"{S}/{{id:guid}}/cancel", Order, (b, ids) => b.PostAsJsonAsync($"{S}/{P(ids, 0)}/cancel", new { reason = "Invasão" }), Is404),
    ];
}
