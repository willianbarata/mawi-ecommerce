using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Mawi.Api.IntegrationTests.TenantIsolation;

/// <summary>CRM (F11): a empresa B não vê nem altera negócios, contatos, atividades, segmentos, campanhas, fidelidade e NPS da A.</summary>
public static class CrmIsolationScenarios
{
    private const string S = "/api/v1/crm";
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

    private static async Task<string> Customer(HttpClient a) =>
        (await (await a.PostAsJsonAsync("/api/v1/customers", new { type = "Individual", name = $"Cliente {Secret}", phone = "11988887777", allowDuplicate = true })).Content.ReadFromJsonAsync<Guid>()).ToString();

    /// <summary>Negócio da A no funil padrão: "negocio|cliente|etapa".</summary>
    private static async Task<string> Deal(HttpClient a)
    {
        var customer = await Customer(a);
        var pipeline = (await Json(await a.GetAsync($"{S}/pipelines")))[0];
        var deal = await Json(await a.PostAsJsonAsync($"{S}/deals", new { title = $"Negócio {Secret}", customerId = Guid.Parse(customer), value = 1000m }));
        return $"{deal.GetProperty("id").GetString()}|{customer}|{pipeline.GetProperty("stages")[1].GetProperty("id").GetString()}";
    }

    private static async Task<string> Lead(HttpClient a) =>
        (await Json(await a.PostAsJsonAsync($"{S}/leads", new { name = $"Contato {Secret}", phone = "11977776666", source = "manual" }))).GetProperty("id").GetString()!;

    /// <summary>Atividade da A vencendo hoje: "atividade|cliente".</summary>
    private static async Task<string> Activity(HttpClient a)
    {
        var customer = await Customer(a);
        var act = await Json(await a.PostAsJsonAsync($"{S}/activities", new { type = "Call", title = $"Ligar {Secret}", customerId = Guid.Parse(customer), dueAt = DateTimeOffset.UtcNow.AddMinutes(-5) }));
        return $"{act.GetProperty("id").GetString()}|{customer}";
    }

    private static async Task<string> SegmentOf(HttpClient a) =>
        (await Json(await a.PostAsJsonAsync($"{S}/segments", new { name = $"Segmento {Secret}", filter = new { minOrders = 0 } }))).GetProperty("id").GetString()!;

    /// <summary>Campanha da A (rascunho): "campanha|segmento".</summary>
    private static async Task<string> Campaign(HttpClient a)
    {
        var segment = await SegmentOf(a);
        var campaign = await Json(await a.PostAsJsonAsync($"{S}/campaigns", new { name = $"Campanha {Secret}", segmentId = Guid.Parse(segment), channel = "WhatsApp", message = "Olá {nome}" }));
        return $"{campaign.GetProperty("id").GetString()}|{segment}";
    }

    private static async Task<string> Card(HttpClient a) =>
        (await Json(await a.PostAsJsonAsync($"{S}/stamp-cards", new { name = $"Cartão {Secret}", itemIds = new[] { Guid.NewGuid() }, required = 10, reward = "1 grátis" }))).GetProperty("id").GetString()!;

    private static readonly Func<HttpClient, Task<string>> Nothing = _ => Task.FromResult(string.Empty);

    private static object Stages => new[] { new { id = Guid.Empty, name = "Etapa B", probability = 50, slaDays = 3 } };

    public static IReadOnlyList<IsolationScenario> All { get; } =
    [
        new("GET", $"{S}/today", Activity, (b, _) => b.GetAsync($"{S}/today"), Clean),
        new("GET", $"{S}/customers/{{id:guid}}", Customer, (b, id) => b.GetAsync($"{S}/customers/{id}"), Is404),
        new("POST", $"{S}/metrics/refresh", Customer, (b, _) => b.PostAsync($"{S}/metrics/refresh", null), Clean),
        new("GET", $"{S}/settings", async a =>
        {
            (await a.PutAsJsonAsync($"{S}/settings", new { marketingIntervalDays = 9, quietStartHour = 22, quietEndHour = 7, surveyEnabled = false, surveyDelayHours = 2, surveyCooldownDays = 10, attributionDays = 5 })).EnsureSuccessStatusCode();
            return string.Empty;
        }, (b, _) => b.GetAsync($"{S}/settings"), async r => (await Json(r)).GetProperty("marketingIntervalDays").GetInt32().ShouldBe(3)),
        new("PUT", $"{S}/settings", Nothing, (b, _) => b.PutAsJsonAsync($"{S}/settings", new { marketingIntervalDays = 1, quietStartHour = 0, quietEndHour = 0, surveyEnabled = true, surveyDelayHours = 1, surveyCooldownDays = 1, attributionDays = 1 }), Clean),
        new("GET", $"{S}/pipelines", async a =>
        {
            (await a.PostAsJsonAsync($"{S}/pipelines", new { name = $"Funil {Secret}", stages = Stages, lossReasons = new[] { "Preço" } })).EnsureSuccessStatusCode();
            return string.Empty;
        }, (b, _) => b.GetAsync($"{S}/pipelines"), Clean),
        new("POST", $"{S}/pipelines", Nothing, (b, _) => b.PostAsJsonAsync($"{S}/pipelines", new { name = "Funil B", stages = Stages }), Clean),
        new("PUT", $"{S}/pipelines/{{id:guid}}", async a => (await Json(await a.GetAsync($"{S}/pipelines")))[0].GetProperty("id").GetString()!,
            (b, id) => b.PutAsJsonAsync($"{S}/pipelines/{id}", new { name = "Invasão", stages = Stages }), Is404),
        new("GET", $"{S}/deals", Deal, (b, _) => b.GetAsync($"{S}/deals"), Clean),
        new("POST", $"{S}/deals", Deal, (b, ids) => b.PostAsJsonAsync($"{S}/deals", new { title = "Invasão", customerId = Guid.Parse(P(ids, 1)) }), Is404),
        new("GET", $"{S}/deals/{{id:guid}}", Deal, (b, ids) => b.GetAsync($"{S}/deals/{P(ids, 0)}"), Is404),
        new("PUT", $"{S}/deals/{{id:guid}}", Deal, (b, ids) => b.PutAsJsonAsync($"{S}/deals/{P(ids, 0)}", new { title = "Invasão", customerName = "B" }), Is404),
        new("PATCH", $"{S}/deals/{{id:guid}}/stage", Deal, (b, ids) => b.PatchAsJsonAsync($"{S}/deals/{P(ids, 0)}/stage", new { stageId = Guid.Parse(P(ids, 2)) }), Is404),
        new("POST", $"{S}/deals/{{id:guid}}/win", Deal, (b, ids) => b.PostAsJsonAsync($"{S}/deals/{P(ids, 0)}/win", new { action = "None" }), Is404),
        new("POST", $"{S}/deals/{{id:guid}}/lose", Deal, (b, ids) => b.PostAsJsonAsync($"{S}/deals/{P(ids, 0)}/lose", new { reason = "Invasão" }), Is404),
        new("GET", $"{S}/leads", Lead, (b, _) => b.GetAsync($"{S}/leads"), Clean),
        new("POST", $"{S}/leads", Nothing, (b, _) => b.PostAsJsonAsync($"{S}/leads", new { name = "Contato B", phone = "11966665555" }), Clean),
        new("POST", $"{S}/leads/{{id:guid}}/convert", Lead, (b, id) => b.PostAsJsonAsync($"{S}/leads/{id}/convert", new { createDeal = true }), Is404),
        new("POST", $"{S}/leads/{{id:guid}}/discard", Lead, (b, id) => b.PostAsync($"{S}/leads/{id}/discard", null), Is404),
        new("GET", $"{S}/activities", Activity, (b, _) => b.GetAsync($"{S}/activities"), Clean),
        new("POST", $"{S}/activities", Activity, (b, ids) => b.PostAsJsonAsync($"{S}/activities", new { type = "Task", title = "Invasão", customerId = Guid.Parse(P(ids, 1)) }), Is404),
        new("PUT", $"{S}/activities/{{id:guid}}", Activity, (b, ids) => b.PutAsJsonAsync($"{S}/activities/{P(ids, 0)}", new { type = "Task", title = "Invasão" }), Is404),
        new("POST", $"{S}/activities/{{id:guid}}/complete", Activity, (b, ids) => b.PostAsJsonAsync($"{S}/activities/{P(ids, 0)}/complete", new { outcome = "x" }), Is404),
        new("GET", $"{S}/segments", SegmentOf, (b, _) => b.GetAsync($"{S}/segments"), Clean),
        new("POST", $"{S}/segments", Nothing, (b, _) => b.PostAsJsonAsync($"{S}/segments", new { name = "Segmento B", filter = new { } }), Clean),
        new("PUT", $"{S}/segments/{{id:guid}}", SegmentOf, (b, id) => b.PutAsJsonAsync($"{S}/segments/{id}", new { name = "Invasão", filter = new { } }), Is404),
        new("POST", $"{S}/segments/preview", Customer, (b, _) => b.PostAsJsonAsync($"{S}/segments/preview", new { }), Clean),
        new("GET", $"{S}/segments/{{id:guid}}/customers", SegmentOf, (b, id) => b.GetAsync($"{S}/segments/{id}/customers"), Is404),
        new("GET", $"{S}/campaigns", Campaign, (b, _) => b.GetAsync($"{S}/campaigns"), Clean),
        new("POST", $"{S}/campaigns", Campaign, (b, ids) => b.PostAsJsonAsync($"{S}/campaigns", new { name = "Invasão", segmentId = Guid.Parse(P(ids, 1)), channel = "WhatsApp", message = "x" }), Is404),
        new("PUT", $"{S}/campaigns/{{id:guid}}", Campaign, (b, ids) => b.PutAsJsonAsync($"{S}/campaigns/{P(ids, 0)}", new { name = "Invasão", segmentId = Guid.Parse(P(ids, 1)), channel = "WhatsApp", message = "x" }), Is404),
        new("POST", $"{S}/campaigns/{{id:guid}}/schedule", Campaign, (b, ids) => b.PostAsJsonAsync($"{S}/campaigns/{P(ids, 0)}/schedule", new { at = (DateTimeOffset?)null }), Is404),
        new("POST", $"{S}/campaigns/{{id:guid}}/cancel", Campaign, (b, ids) => b.PostAsync($"{S}/campaigns/{P(ids, 0)}/cancel", null), Is404),
        new("GET", $"{S}/campaigns/{{id:guid}}/metrics", Campaign, (b, ids) => b.GetAsync($"{S}/campaigns/{P(ids, 0)}/metrics"), Is404),
        new("POST", $"{S}/campaigns/dispatch", Campaign, (b, _) => b.PostAsync($"{S}/campaigns/dispatch", null), Clean),
        new("GET", $"{S}/loyalty/program", async a =>
        {
            (await a.PutAsJsonAsync($"{S}/loyalty/program", new { type = "Cashback", active = true, cashbackPercent = 7m, pointsPerReal = 1m, pointValue = 0.05m, expirationDays = 90, minimumRedeem = 5m })).EnsureSuccessStatusCode();
            return string.Empty;
        }, (b, _) => b.GetAsync($"{S}/loyalty/program"), async r => (await Json(r)).GetProperty("cashbackPercent").GetDecimal().ShouldBe(5m)),
        new("PUT", $"{S}/loyalty/program", Nothing, (b, _) => b.PutAsJsonAsync($"{S}/loyalty/program", new { type = "Points", active = false, cashbackPercent = 1m, pointsPerReal = 1m, pointValue = 0.01m, expirationDays = 0, minimumRedeem = 0m }), Clean),
        new("GET", $"{S}/loyalty/{{customerId:guid}}/ledger", Customer, (b, id) => b.GetAsync($"{S}/loyalty/{id}/ledger"), Is404),
        new("POST", $"{S}/loyalty/{{customerId:guid}}/redeem", Customer, (b, id) => b.PostAsJsonAsync($"{S}/loyalty/{id}/redeem", new { amount = 10m }), Is404),
        new("POST", $"{S}/loyalty/{{customerId:guid}}/adjust", Customer, (b, id) => b.PostAsJsonAsync($"{S}/loyalty/{id}/adjust", new { amount = 10m, description = "Invasão" }), Is404),
        new("POST", $"{S}/loyalty/expire", Nothing, (b, _) => b.PostAsync($"{S}/loyalty/expire", null), Clean),
        new("GET", $"{S}/stamp-cards", Card, (b, _) => b.GetAsync($"{S}/stamp-cards"), Clean),
        new("POST", $"{S}/stamp-cards", Nothing, (b, _) => b.PostAsJsonAsync($"{S}/stamp-cards", new { name = "Cartão B", itemIds = new[] { Guid.NewGuid() }, required = 5, reward = "Brinde" }), Clean),
        new("PUT", $"{S}/stamp-cards/{{id:guid}}", Card, (b, id) => b.PutAsJsonAsync($"{S}/stamp-cards/{id}", new { name = "Invasão", itemIds = new[] { Guid.NewGuid() }, required = 2, reward = "x" }), Is404),
        new("POST", $"{S}/stamp-cards/{{id:guid}}/redeem", Card, (b, id) => b.PostAsJsonAsync($"{S}/stamp-cards/{id}/redeem", new { customerId = Guid.NewGuid() }), Is404),
        new("GET", $"{S}/nps", Nothing, (b, _) => b.GetAsync($"{S}/nps?from={DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-30):yyyy-MM-dd}&to={DateOnly.FromDateTime(DateTime.UtcNow).AddDays(1):yyyy-MM-dd}"), Clean),
        new("POST", $"{S}/surveys", Customer, (b, id) => b.PostAsJsonAsync($"{S}/surveys", new { customerId = Guid.Parse(id) }), Is404),
        new("POST", $"{S}/surveys/dispatch", Nothing, (b, _) => b.PostAsync($"{S}/surveys/dispatch", null), Clean),
    ];
}
