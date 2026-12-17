using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Mawi.Api.IntegrationTests.TenantIsolation;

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

    private static object ChecklistBody(string name) => new { name, stage = "Entry", fields = new[] { new { key = "liga", label = "Liga?", type = "YesNo", required = true } }, typeIds = Array.Empty<Guid>() };

    private static async Task<string> Checklist(HttpClient a) =>
        (await Json(await a.PostAsJsonAsync($"{S}/checklist-templates", ChecklistBody($"Checklist {Secret}")))).GetProperty("id").GetString()!;

    /// <summary>OS e modelo de checklist da A: "os|modelo".</summary>
    private static async Task<string> OrderWithChecklist(HttpClient a)
    {
        var template = await Checklist(a);
        var os = await Order(a);
        return $"{P(os, 0)}|{template}";
    }

    private static string Day(int h) => Uri.EscapeDataString(new DateTimeOffset(DateTime.UtcNow.Date.AddDays(2).AddHours(h), TimeSpan.Zero).ToString("O"));

    /// <summary>Visita da A: "visita|os|itemDaOs|modelo".</summary>
    private static async Task<string> Visit(HttpClient a)
    {
        var os = await Order(a);
        var template = await Checklist(a);
        var visit = await Json(await a.PostAsJsonAsync($"{S}/{P(os, 0)}/visits", new { technicianUserId = Guid.NewGuid(), startAt = new DateTimeOffset(DateTime.UtcNow.Date.AddDays(2).AddHours(12), TimeSpan.Zero), durationMinutes = 60, address = $"Endereço {Secret}" }));
        return $"{visit.GetProperty("id").GetString()}|{P(os, 0)}|{P(os, 2)}|{template}";
    }

    /// <summary>Contrato da A: "contrato|cliente".</summary>
    private static async Task<string> Contract(HttpClient a)
    {
        var os = await Order(a);
        var contract = await Json(await a.PostAsJsonAsync($"{S}/contracts", new { name = $"Contrato {Secret}", customerId = Guid.Parse(P(os, 1)), intervalMonths = 3, startDate = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-80), leadDays = 30 }));
        return $"{contract.GetProperty("id").GetString()}|{P(os, 1)}";
    }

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
        new("POST", $"{S}/{{id:guid}}/warranty-claim", Order, (b, ids) => b.PostAsJsonAsync($"{S}/{P(ids, 0)}/warranty-claim", new { report = "Invasão" }), Is404),
        new("POST", $"{S}/{{id:guid}}/timer/start", Order, (b, ids) => b.PostAsync($"{S}/{P(ids, 0)}/timer/start", null), Is404),
        new("POST", $"{S}/{{id:guid}}/timer/stop", Order, (b, ids) => b.PostAsync($"{S}/{P(ids, 0)}/timer/stop", null), Is404),
        new("PUT", $"{S}/{{id:guid}}/checklists/{{templateId:guid}}", OrderWithChecklist, (b, ids) => b.PutAsJsonAsync($"{S}/{P(ids, 0)}/checklists/{P(ids, 1)}", new { answers = new Dictionary<string, string> { ["liga"] = "no" } }), Is404),
        new("GET", $"{S}/checklist-templates", Checklist, (b, _) => b.GetAsync($"{S}/checklist-templates"), Clean),
        new("POST", $"{S}/checklist-templates", Nothing, (b, _) => b.PostAsJsonAsync($"{S}/checklist-templates", ChecklistBody("Checklist B")), Clean),
        new("PUT", $"{S}/checklist-templates/{{id:guid}}", Checklist, (b, id) => b.PutAsJsonAsync($"{S}/checklist-templates/{id}", ChecklistBody("Invasão")), Is404),
        new("GET", $"{S}/settings", async a =>
        {
            (await a.PutAsJsonAsync($"{S}/settings", new { storageGraceDays = 11, storageFeePerDay = 7m, readyNotice = false, publicRequests = false })).EnsureSuccessStatusCode();
            return string.Empty;
        }, (b, _) => b.GetAsync($"{S}/settings"), async r => (await Json(r)).GetProperty("storageGraceDays").GetInt32().ShouldBe(30)),
        new("PUT", $"{S}/settings", Nothing, (b, _) => b.PutAsJsonAsync($"{S}/settings", new { storageGraceDays = 1, storageFeePerDay = 1m, readyNotice = true, publicRequests = true }), Clean),
        new("POST", $"{S}/storage-notices", Order, (b, _) => b.PostAsync($"{S}/storage-notices", null), async r => (await Json(r)).GetInt32().ShouldBe(0)),
        new("GET", $"{S}/contracts", Contract, (b, _) => b.GetAsync($"{S}/contracts"), Clean),
        new("POST", $"{S}/contracts", Contract, (b, ids) => b.PostAsJsonAsync($"{S}/contracts", new { name = "Invasão", customerId = Guid.Parse(P(ids, 1)), intervalMonths = 1, startDate = DateOnly.FromDateTime(DateTime.UtcNow) }), Is404),
        new("PUT", $"{S}/contracts/{{id:guid}}", Contract, (b, ids) => b.PutAsJsonAsync($"{S}/contracts/{P(ids, 0)}", new { name = "Invasão", customerId = Guid.Parse(P(ids, 1)), intervalMonths = 1, startDate = DateOnly.FromDateTime(DateTime.UtcNow) }), Is404),
        new("POST", $"{S}/{{id:guid}}/visits", Order, (b, ids) => b.PostAsJsonAsync($"{S}/{P(ids, 0)}/visits", new { technicianUserId = Guid.NewGuid(), startAt = DateTimeOffset.UtcNow.AddDays(3), durationMinutes = 60 }), Is404),
        new("GET", $"{S}/visits", Visit, (b, _) => b.GetAsync($"{S}/visits?from={Day(0)}&to={Day(23)}"), Clean),
        new("POST", $"{S}/visits/{{id:guid}}/check-in", Visit, (b, ids) => b.PostAsJsonAsync($"{S}/visits/{P(ids, 0)}/check-in", new { latitude = 0.0, longitude = 0.0 }), Is404),
        new("POST", $"{S}/visits/{{id:guid}}/check-out", Visit, (b, ids) => b.PostAsJsonAsync($"{S}/visits/{P(ids, 0)}/check-out", new { notes = "Invasão" }), Is404),
        new("POST", $"{S}/visits/{{id:guid}}/cancel", Visit, (b, ids) => b.PostAsync($"{S}/visits/{P(ids, 0)}/cancel", null), Is404),
        new("POST", $"{S}/{{id:guid}}/proofs", Order, (b, ids) => b.PostAsJsonAsync($"{S}/{P(ids, 0)}/proofs", new { fileId = Guid.NewGuid() }), Is404),
        new("GET", $"{S}/reports", Order, (b, _) => b.GetAsync($"{S}/reports?from={DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-2):yyyy-MM-dd}&to={DateOnly.FromDateTime(DateTime.UtcNow).AddDays(1):yyyy-MM-dd}"), async r =>
        {
            await Clean(r);
            (await Json(r)).GetProperty("opened").GetInt32().ShouldBe(0);
        }),
        new("GET", $"{S}/{{id:guid}}/pdf", Order, (b, ids) => b.GetAsync($"{S}/{P(ids, 0)}/pdf?kind=report"), Is404),
        new("GET", $"{S}/me/agenda", Visit, (b, _) => b.GetAsync($"{S}/me/agenda?from={Day(0)}&to={Day(23)}"), Clean),
        new("GET", $"{S}/me/checklist-templates", Checklist, (b, _) => b.GetAsync($"{S}/me/checklist-templates"), Clean),
        new("GET", $"{S}/me/orders/{{id:guid}}", Visit, (b, ids) => b.GetAsync($"{S}/me/orders/{P(ids, 1)}"), Is404),
        new("GET", $"{S}/me/orders/{{id:guid}}/pdf", Visit, (b, ids) => b.GetAsync($"{S}/me/orders/{P(ids, 1)}/pdf"), Is404),
        new("PUT", $"{S}/me/orders/{{id:guid}}/checklists/{{templateId:guid}}", Visit, (b, ids) => b.PutAsJsonAsync($"{S}/me/orders/{P(ids, 1)}/checklists/{P(ids, 3)}", new { answers = new Dictionary<string, string> { ["liga"] = "no" } }), Is404),
        new("POST", $"{S}/me/orders/{{id:guid}}/items/{{itemId:guid}}/apply", Visit, (b, ids) => b.PostAsync($"{S}/me/orders/{P(ids, 1)}/items/{P(ids, 2)}/apply", null), Is404),
        new("POST", $"{S}/me/orders/{{id:guid}}/stage", Visit, (b, ids) => b.PostAsJsonAsync($"{S}/me/orders/{P(ids, 1)}/stage", new { status = "InProgress" }), Is404),
        new("POST", $"{S}/me/orders/{{id:guid}}/timer/{{action:regex(^(start|stop)$)}}", Visit, (b, ids) => b.PostAsync($"{S}/me/orders/{P(ids, 1)}/timer/start", null), Is404),
        new("POST", $"{S}/me/visits/{{id:guid}}/check-in", Visit, (b, ids) => b.PostAsJsonAsync($"{S}/me/visits/{P(ids, 0)}/check-in", new { latitude = 0.0, longitude = 0.0 }), Is404),
        new("POST", $"{S}/me/visits/{{id:guid}}/check-out", Visit, (b, ids) => b.PostAsJsonAsync($"{S}/me/visits/{P(ids, 0)}/check-out", new { notes = "Invasão" }), Is404),
        new("POST", $"{S}/contracts/generate", Contract, (b, _) => b.PostAsync($"{S}/contracts/generate", null), async r => (await Json(r)).GetInt32().ShouldBe(0)),
    ];
}
