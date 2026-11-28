using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Orbe.Api.IntegrationTests.TenantIsolation;

/// <summary>Fiscal (F6): a empresa B não lê, emite, cancela nem exporta notas da A.</summary>
public static class FiscalIsolationScenarios
{
    private const string F = "/api/v1/fiscal";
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
        body.ShouldNotContain("110042490114");
    }

    private static async Task<JsonElement> Json(HttpResponseMessage r)
    {
        var body = await r.Content.ReadAsStringAsync();
        r.IsSuccessStatusCode.ShouldBeTrue(body);
        return JsonSerializer.Deserialize<JsonElement>(body);
    }

    private static object ConfigBody(string ie, string subject = Secret, string email = "contador.secreto@teste.com") => new
    {
        regime = "SimplesNacional", stateCode = "SP", stateRegistration = ie, municipalRegistration = (string?)null, municipalServiceCode = (string?)null,
        certificateExpiresAt = (DateTimeOffset?)null, certificateSubject = subject, cscId = (string?)null, cscToken = (string?)null, accountantEmail = email,
        simulateSefazOutage = false, series = Array.Empty<object>(), autoIssue = Array.Empty<object>(),
    };

    private static async Task<string> Config(HttpClient a)
    {
        (await a.PutAsJsonAsync($"{F}/config", ConfigBody("110042490114"))).EnsureSuccessStatusCode();
        return "config";
    }

    private static async Task<string> Rule(HttpClient a) =>
        (await Json(await a.PostAsJsonAsync($"{F}/rules", new { name = "Regra Secreto A", operation = "SaleInState", ncmPrefix = "1905", validFrom = "2026-01-01", cfop = "5102", taxCode = "102", pisCofinsCst = "49", icmsRate = 0m, pisRate = 0m, cofinsRate = 0m, issRate = 0m, cbsRate = 0.9m, ibsRate = 0.1m, isRate = 0m })))
            .GetProperty("id").GetString()!;

    /// <summary>Pedido pago da A (cliente "Cliente Secreto A").</summary>
    private static async Task<string> Order(HttpClient a)
    {
        (await a.PostAsync($"{F}/rules/presets", null)).EnsureSuccessStatusCode();
        await Config(a);
        var fiscal = new { ncm = "19059090", cest = (string?)null, cfop = "5102", origin = 0, taxCode = "102", serviceCode = (string?)null, cbsIbsClass = (string?)null };
        var item = await (await a.PostAsJsonAsync("/api/v1/catalog/items", new { type = "Product", name = "Pizza Secreto A", price = 30m, unit = "UN", trackStock = false, fiscal })).Content.ReadFromJsonAsync<Guid>();
        var order = await Json(await a.PostAsJsonAsync("/api/v1/sales/orders", new { channel = "Phone", serviceType = "Takeout", customerName = "Cliente Secreto A", lines = new[] { new { itemId = item, quantity = 1 } }, place = true }));
        return order.GetProperty("id").GetString()!;
    }

    private static async Task<string> Document(HttpClient a)
    {
        var order = await Order(a);
        var docs = await Json(await a.PostAsJsonAsync($"{F}/orders/{order}/issue", new { type = "Nfce", recipientName = "Cliente Secreto A" }));
        return docs[0].GetProperty("id").GetString()!;
    }

    private static readonly Func<HttpClient, Task<string>> Nothing = _ => Task.FromResult("nada");

    private static string Month => TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo")).ToString("yyyy-MM");

    public static IReadOnlyList<IsolationScenario> All { get; } =
    [
        new("GET", $"{F}/config", Config, (b, _) => b.GetAsync($"{F}/config"), Clean),
        new("PUT", $"{F}/config", Config, (b, _) => b.PutAsJsonAsync($"{F}/config", ConfigBody("999999999999", "CN=Empresa B", "contador.b@teste.com")), Clean),
        new("POST", $"{F}/config/environment", Config, (b, _) => b.PostAsJsonAsync($"{F}/config/environment", new { environment = "Homologation" }), Is404),
        new("POST", $"{F}/config/certificate-check", Config, (b, _) => b.PostAsync($"{F}/config/certificate-check", null), Clean),

        new("GET", $"{F}/rules", Rule, (b, _) => b.GetAsync($"{F}/rules"), Clean),
        new("POST", $"{F}/rules", Nothing, (b, _) => b.PostAsJsonAsync($"{F}/rules", new { name = "Regra B", operation = "SaleInState", validFrom = "2026-01-01", cfop = "5102", taxCode = "102", icmsRate = 0m, pisRate = 0m, cofinsRate = 0m, issRate = 0m, cbsRate = 0m, ibsRate = 0m, isRate = 0m }), Clean),
        new("PUT", $"{F}/rules/{{id:guid}}", Rule, (b, id) => b.PutAsJsonAsync($"{F}/rules/{id}", new { name = "Invasão", operation = "SaleInState", validFrom = "2026-01-01", cfop = "5102", taxCode = "102", icmsRate = 0m, pisRate = 0m, cofinsRate = 0m, issRate = 0m, cbsRate = 0m, ibsRate = 0m, isRate = 0m }), Is404),
        new("DELETE", $"{F}/rules/{{id:guid}}", Rule, (b, id) => b.DeleteAsync($"{F}/rules/{id}"), Is404),
        new("POST", $"{F}/rules/presets", Rule, (b, _) => b.PostAsync($"{F}/rules/presets", null), Clean),
        new("GET", $"{F}/rules/simulate", Rule, (b, _) => b.GetAsync($"{F}/rules/simulate?ncm=19059090&operation=SaleInState&amount=100"), Clean),

        new("GET", $"{F}/documents", Document, (b, _) => b.GetAsync($"{F}/documents"), Clean),
        new("GET", $"{F}/documents/{{id:guid}}", Document, (b, id) => b.GetAsync($"{F}/documents/{id}"), Is404),
        new("GET", $"{F}/documents/{{id:guid}}/xml", Document, (b, id) => b.GetAsync($"{F}/documents/{id}/xml"), Is404),
        new("GET", $"{F}/documents/{{id:guid}}/danfe", Document, (b, id) => b.GetAsync($"{F}/documents/{id}/danfe"), Is404),
        new("GET", $"{F}/orders/{{orderId:guid}}/documents", Document, (b, id) => b.GetAsync($"{F}/orders/{Guid.NewGuid()}/documents"), Clean),
        new("POST", $"{F}/orders/{{orderId:guid}}/issue", Order, (b, order) => b.PostAsJsonAsync($"{F}/orders/{order}/issue", new { type = "Nfce" }), Is404),
        new("POST", $"{F}/documents/{{id:guid}}/retry", Document, (b, id) => b.PostAsJsonAsync($"{F}/documents/{id}/retry", new { }), Is404),
        new("POST", $"{F}/documents/{{id:guid}}/cancel", Document, (b, id) => b.PostAsJsonAsync($"{F}/documents/{id}/cancel", new { reason = "Invasão de outra empresa tentando cancelar" }), Is404),
        new("POST", $"{F}/documents/{{id:guid}}/correction", Document, (b, id) => b.PostAsJsonAsync($"{F}/documents/{id}/correction", new { text = "Invasão de outra empresa tentando corrigir" }), Is404),
        new("POST", $"{F}/documents/transmit-contingency", Document, (b, _) => b.PostAsync($"{F}/documents/transmit-contingency", null), async r => (await r.Content.ReadAsStringAsync()).ShouldBe("0")),
        new("POST", $"{F}/disablements", Nothing, (b, _) => b.PostAsJsonAsync($"{F}/disablements", new { type = "Nfce", series = 1, fromNumber = 900, toNumber = 901, reason = "Inutilização da empresa B" }), Clean),
        new("GET", $"{F}/disablements", async a =>
        {
            (await a.PostAsJsonAsync($"{F}/disablements", new { type = "Nfce", series = 1, fromNumber = 500, toNumber = 501, reason = $"Inutilização {Secret} faixa livre" })).EnsureSuccessStatusCode();
            return "nada";
        }, (b, _) => b.GetAsync($"{F}/disablements"), Clean),
        new("GET", $"{F}/exports/{{month}}", Document, (b, _) => b.GetAsync($"{F}/exports/{Month}"), async r => (await r.Content.ReadAsStringAsync()).ShouldContain("\"authorized\":0")),
        new("GET", $"{F}/exports/{{month}}/zip", Document, (b, _) => b.GetAsync($"{F}/exports/{Month}/zip"), async r =>
        {
            r.StatusCode.ShouldBe(HttpStatusCode.OK);
            using var zip = new System.IO.Compression.ZipArchive(await r.Content.ReadAsStreamAsync());
            zip.Entries.Count(e => e.FullName.EndsWith(".xml", StringComparison.Ordinal)).ShouldBe(0);
            using var reader = new StreamReader(zip.GetEntry("resumo.csv")!.Open());
            (await reader.ReadToEndAsync()).Split('\n', StringSplitOptions.RemoveEmptyEntries).Length.ShouldBe(1);
        }),
        new("POST", $"{F}/exports/{{month}}/send", Config, (b, _) => b.PostAsync($"{F}/exports/{Month}/send", null), async r => (await r.Content.ReadAsStringAsync()).ShouldContain("fiscal.no_accountant")),
    ];
}
