using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Mawi.Api.IntegrationTests.TenantIsolation;

/// <summary>PDV (F7): a empresa B não vê, pareia, opera nem imprime nos caixas da A — nem pelo agente de impressão.</summary>
public static class PosIsolationScenarios
{
    private const string P = "/api/v1/pos";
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

    private static async Task Refused(HttpResponseMessage r)
    {
        var body = await r.Content.ReadAsStringAsync();
        r.IsSuccessStatusCode.ShouldBeFalse(body);
        body.ShouldNotContain(Secret);
    }

    private static async Task<JsonElement> Json(HttpResponseMessage r)
    {
        var body = await r.Content.ReadAsStringAsync();
        r.IsSuccessStatusCode.ShouldBeTrue(body);
        return JsonSerializer.Deserialize<JsonElement>(body);
    }

    private static Task<string> Terminal(HttpClient a) => NamedTerminal(a, $"Caixa {Secret}");

    private static async Task<string> NamedTerminal(HttpClient a, string name) =>
        (await Json(await a.PostAsJsonAsync($"{P}/terminals", new { name, settings = new { paperWidth = 80, openDrawer = false, quickMode = false, issueNfce = false, cashLimit = 1000m, discountLimitPercent = 10m } })))
            .GetProperty("id").GetString()!;

    /// <summary>Caixa da A pareado com o próprio cliente da A (cabeçalho do aparelho).</summary>
    private static async Task<string> Paired(HttpClient a)
    {
        var terminal = await Terminal(a);
        var code = (await Json(await a.PostAsync($"{P}/terminals/{terminal}/pairing-code", null))).GetProperty("code").GetString();
        var paired = await Json(await a.PostAsJsonAsync($"{P}/terminals/pair", new { code, deviceName = $"Tablet {Secret}" }));
        a.DefaultRequestHeaders.Add("X-Pos-Device", paired.GetProperty("deviceKey").GetString());
        return terminal;
    }

    private static async Task<string> OpenSession(HttpClient a)
    {
        var terminal = await Paired(a);
        return (await Json(await a.PostAsJsonAsync($"{P}/terminals/{terminal}/session/open", new { openingAmount = 100m, operatorName = $"Operador {Secret}" })))
            .GetProperty("id").GetString()!;
    }

    private static async Task<string> Item(HttpClient a) =>
        (await (await a.PostAsJsonAsync("/api/v1/catalog/items", new { type = "Product", name = $"Item {Secret}", price = 77.70m, unit = "UN", trackStock = false, barcodes = new[] { "7891999000017" }, channels = new[] { "pos" } }))
            .Content.ReadFromJsonAsync<Guid>()).ToString();

    /// <summary>Venda da A: devolve "terminal|pedido".</summary>
    private static async Task<string> Sale(HttpClient a)
    {
        var item = await Item(a);
        var terminal = await Paired(a);
        (await a.PostAsJsonAsync($"{P}/terminals/{terminal}/session/open", new { openingAmount = 100m, operatorName = "Operador" })).EnsureSuccessStatusCode();
        var sale = await Json(await a.PostAsJsonAsync($"{P}/sales", SaleBody(Guid.Parse(terminal), Guid.Parse(item))));
        return $"{terminal}|{sale.GetProperty("orderId").GetString()}";
    }

    private static object SaleBody(Guid terminal, Guid item) => new
    {
        clientId = Guid.CreateVersion7(), terminalId = terminal, lines = new[] { new { itemId = item, quantity = 1m } },
        payments = new[] { new { method = "Cash", amount = 77.70m, received = 77.70m } }, offline = false,
    };

    private static async Task<string> Job(HttpClient a)
    {
        var terminal = await Terminal(a);
        return (await Json(await a.PostAsync($"{P}/terminals/{terminal}/print-test", null))).GetProperty("id").GetString()!;
    }

    /// <summary>Agente de impressão da empresa B (chave própria).</summary>
    private static async Task<HttpClient> AgentOf(HttpClient b)
    {
        var terminal = await NamedTerminal(b, "Caixa B");
        var key = (await Json(await b.PostAsJsonAsync($"{P}/terminals/{terminal}/agents", new { name = "PC B" }))).GetProperty("key").GetString()!;
        // O cliente de teste fala com o servidor em memória: o mesmo cliente segue, só que sem o login do B e com a chave do agente.
        b.DefaultRequestHeaders.Authorization = null;
        b.DefaultRequestHeaders.Add("X-Agent-Key", key);
        return b;
    }

    private static readonly Func<HttpClient, Task<string>> Nothing = _ => Task.FromResult(string.Empty);

    public static IReadOnlyList<IsolationScenario> All { get; } =
    [
        new("GET", $"{P}/terminals", Terminal, (b, _) => b.GetAsync($"{P}/terminals"), Clean),
        new("POST", $"{P}/terminals", Nothing, (b, _) => b.PostAsJsonAsync($"{P}/terminals", new { name = "Caixa B" }), Clean),
        new("PUT", $"{P}/terminals/{{id:guid}}", Terminal, (b, id) => b.PutAsJsonAsync($"{P}/terminals/{id}", new { name = "Invasão" }), Is404),
        new("POST", $"{P}/terminals/{{id:guid}}/pairing-code", Terminal, (b, id) => b.PostAsync($"{P}/terminals/{id}/pairing-code", null), Is404),
        new("POST", $"{P}/terminals/pair", async a =>
        {
            var terminal = await Terminal(a);
            return (await Json(await a.PostAsync($"{P}/terminals/{terminal}/pairing-code", null))).GetProperty("code").GetString()!;
        }, (b, code) => b.PostAsJsonAsync($"{P}/terminals/pair", new { code, deviceName = "Aparelho B" }), Refused),
        new("GET", $"{P}/terminals/{{id:guid}}/device", Paired, (b, id) => b.GetAsync($"{P}/terminals/{id}/device"), Is404),
        new("GET", $"{P}/terminals/{{id:guid}}/print-jobs", Paired, (b, id) => b.GetAsync($"{P}/terminals/{id}/print-jobs"), Is404),
        new("POST", $"{P}/terminals/{{id:guid}}/print-test", Terminal, (b, id) => b.PostAsync($"{P}/terminals/{id}/print-test", null), Is404),
        new("GET", $"{P}/terminals/{{id:guid}}/agents", Terminal, (b, id) => b.GetAsync($"{P}/terminals/{id}/agents"), Is404),
        new("POST", $"{P}/terminals/{{id:guid}}/agents", Terminal, (b, id) => b.PostAsJsonAsync($"{P}/terminals/{id}/agents", new { name = "Agente B" }), Is404),

        new("GET", $"{P}/terminals/{{id:guid}}/session", Paired, (b, id) => b.GetAsync($"{P}/terminals/{id}/session"), Is404),
        new("GET", $"{P}/terminals/{{id:guid}}/session/suggested-opening", Paired, (b, id) => b.GetAsync($"{P}/terminals/{id}/session/suggested-opening"), Is404),
        new("POST", $"{P}/terminals/{{id:guid}}/session/open", Paired, (b, id) => b.PostAsJsonAsync($"{P}/terminals/{id}/session/open", new { openingAmount = 1m, operatorName = "B" }), Is404),
        new("POST", $"{P}/terminals/{{id:guid}}/session/movements", Paired, (b, id) => b.PostAsJsonAsync($"{P}/terminals/{id}/session/movements", new { kind = "withdrawal", amount = 1m, reason = "Invasão" }), Is404),
        new("POST", $"{P}/terminals/{{id:guid}}/session/close", Paired, (b, id) => b.PostAsJsonAsync($"{P}/terminals/{id}/session/close", new { count = Array.Empty<object>(), blind = true }), Is404),
        new("GET", $"{P}/sessions", OpenSession, (b, _) => b.GetAsync($"{P}/sessions"), Clean),
        new("GET", $"{P}/sessions/{{id:guid}}/report", OpenSession, (b, id) => b.GetAsync($"{P}/sessions/{id}/report"), Is404),

        new("GET", $"{P}/sync/catalog", Item, (b, _) => b.GetAsync($"{P}/sync/catalog"), Clean),
        new("GET", $"{P}/terminals/{{id:guid}}/lookup", async a =>
        {
            await Item(a);
            return await Paired(a);
        }, (b, id) => b.GetAsync($"{P}/terminals/{id}/lookup?code=7891999000017"), Is404),
        new("POST", $"{P}/sales/preview", Item, (b, item) => b.PostAsJsonAsync($"{P}/sales/preview", new { lines = new[] { new { itemId = Guid.Parse(item), quantity = 1m } } }), async r =>
        {
            var body = await r.Content.ReadAsStringAsync();
            body.ShouldNotContain("77.7");
            body.ShouldNotContain(Secret);
        }),
        new("POST", $"{P}/sales", Sale, (b, ids) => b.PostAsJsonAsync($"{P}/sales", SaleBody(Guid.Parse(ids.Split('|')[0]), Guid.NewGuid())), Is404),
        new("POST", $"{P}/sales/batch", Sale, (b, ids) => b.PostAsJsonAsync($"{P}/sales/batch", new { sales = new[] { SaleBody(Guid.Parse(ids.Split('|')[0]), Guid.NewGuid()) } }), async r =>
        {
            var body = await r.Content.ReadAsStringAsync();
            r.IsSuccessStatusCode.ShouldBeTrue(body);
            JsonSerializer.Deserialize<JsonElement>(body).EnumerateArray().ShouldAllBe(x => !x.GetProperty("ok").GetBoolean());
            body.ShouldNotContain(Secret);
        }),
        new("GET", $"{P}/terminals/{{id:guid}}/sales", Sale, (b, ids) => b.GetAsync($"{P}/terminals/{ids.Split('|')[0]}/sales"), Is404),
        new("POST", $"{P}/terminals/{{id:guid}}/sales/{{orderId:guid}}/cancel", Sale, (b, ids) => b.PostAsJsonAsync($"{P}/terminals/{ids.Split('|')[0]}/sales/{ids.Split('|')[1]}/cancel", new { reason = "Invasão" }), Is404),

        // Agente de impressão: entra sem login, a empresa vem da chave. A chave do B nunca pega nem confirma trabalho da A.
        new("GET", "/api/v1/agent/jobs/next", Job, async (b, _) => await (await AgentOf(b)).GetAsync("/api/v1/agent/jobs/next"), async r =>
        {
            var body = await r.Content.ReadAsStringAsync();
            r.IsSuccessStatusCode.ShouldBeTrue(body);
            body.ShouldNotContain(Secret);
            body.ShouldBeOneOf("", "null");
        }),
        new("POST", "/api/v1/agent/jobs/{id:guid}/result", Job, async (b, id) => await (await AgentOf(b)).PostAsJsonAsync($"/api/v1/agent/jobs/{id}/result", new { ok = true }), Is404),
    ];
}
