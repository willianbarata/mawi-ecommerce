using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Orbe.Api.IntegrationTests.Infrastructure;
using Shouldly;
using Xunit;

namespace Orbe.Api.IntegrationTests.Modules;

/// <summary>Campo, app do técnico, projetos (arte/prova), relatórios e PDFs da OS (F10-BE-09/11, FE-06/07).</summary>
[Collection(ApiCollection.Name)]
public sealed class ServiceOrdersFieldTests(ApiFixture fixture)
{
    private const string S = "/api/v1/service-orders";
    private const string Pub = "/api/v1/public/service-orders";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private sealed record World(Guid Tenant, string Host, HttpClient Admin);

    private static async Task<JsonElement> Ok(HttpResponseMessage r)
    {
        var body = await r.Content.ReadAsStringAsync();
        r.IsSuccessStatusCode.ShouldBeTrue(body);
        return string.IsNullOrEmpty(body) ? default : JsonSerializer.Deserialize<JsonElement>(body, Json);
    }

    private static async Task Fails(HttpResponseMessage r, HttpStatusCode status, string code)
    {
        var body = await r.Content.ReadAsStringAsync();
        r.StatusCode.ShouldBe(status, body);
        body.ShouldContain(code);
    }

    private async Task<World> WorldAsync()
    {
        var tenant = Guid.CreateVersion7();
        var a = fixture.Factory.ClientFor(tenant, "*");
        var host = $"campo-{Guid.NewGuid():N}.orbe.test";
        (await a.PutAsJsonAsync("/api/v1/storefront", new { name = "Clima Frio", type = "Ecommerce", primaryDomain = host })).EnsureSuccessStatusCode();
        (await a.PostAsync("/api/v1/storefront/publish", null)).EnsureSuccessStatusCode();
        return new World(tenant, host, a);
    }

    private HttpClient Technician(Guid tenant, Guid userId)
    {
        var c = fixture.Factory.CreateClient();
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ApiFactory.CreateToken(tenant, userId, ["serviceorders.own.read", "serviceorders.own.write", "files.files.write"]));
        return c;
    }

    private HttpClient Public(string host)
    {
        var c = fixture.Factory.CreateClient();
        c.DefaultRequestHeaders.Host = host;
        return c;
    }

    private static async Task<Guid> FieldOrder(HttpClient a, string report = "Ar-condicionado pingando")
    {
        var type = (await Ok(await a.PostAsJsonAsync($"{S}/types", new { name = $"Campo {Guid.NewGuid():N}"[..12], requiresApproval = false, defaultDueDays = 2, warrantyDays = 90 }))).GetProperty("id").GetGuid();
        var os = (await Ok(await a.PostAsJsonAsync(S, new { typeId = type, customerName = "Condomínio Solar", customerPhone = "1133335555", report }))).GetProperty("id").GetGuid();
        await Ok(await a.PutAsJsonAsync($"{S}/{os}", new { diagnosis = (string?)null, priority = "Normal", serviceAddress = "Rua das Flores, 100 — Sala 3" }));
        return os;
    }

    private static DateTimeOffset Tomorrow(int hour) => new DateTimeOffset(DateTime.UtcNow.Date.AddDays(1).AddHours(hour + 3), TimeSpan.Zero);

    private static async Task<Guid> Upload(HttpClient c, string name) =>
        (await Ok(await FilesEndpointTests.UploadAsync(c, FilesEndpointTests.Png(640, 480), name, "image/png", "service_order_photo"))).GetProperty("id").GetGuid();

    [Fact]
    public async Task F10_BE_09_visita_com_check_in_e_check_out_geolocalizados_no_app_do_tecnico()
    {
        var w = await WorldAsync();
        var tech = Guid.CreateVersion7();
        var os = await FieldOrder(w.Admin);
        var other = await FieldOrder(w.Admin, "Outra OS de outro técnico");
        var visit = await Ok(await w.Admin.PostAsJsonAsync($"{S}/{os}/visits", new { technicianUserId = tech, startAt = Tomorrow(9), durationMinutes = 120 }));
        visit.GetProperty("address").GetString().ShouldBe("Rua das Flores, 100 — Sala 3"); // endereço da OS
        await Fails(await w.Admin.PostAsJsonAsync($"{S}/{other}/visits", new { technicianUserId = tech, startAt = Tomorrow(10), durationMinutes = 60 }), HttpStatusCode.Conflict, "serviceorders.visit_conflict");

        var app = Technician(w.Tenant, tech);
        var agenda = await Ok(await app.GetAsync($"{S}/me/agenda?from={Uri.EscapeDataString(Tomorrow(0).ToString("O"))}&to={Uri.EscapeDataString(Tomorrow(23).ToString("O"))}"));
        agenda.GetProperty("visits").EnumerateArray().Single().GetProperty("orderId").GetGuid().ShouldBe(os);
        (await app.GetAsync($"{S}/me/orders/{other}")).StatusCode.ShouldBe(HttpStatusCode.NotFound); // OS de outro técnico
        (await app.GetAsync($"{S}/{os}")).StatusCode.ShouldBe(HttpStatusCode.Forbidden); // sem acesso ao painel

        var visitId = visit.GetProperty("id").GetGuid();
        await Fails(await app.PostAsJsonAsync($"{S}/me/visits/{visitId}/check-in", new { latitude = 123.0, longitude = -46.6 }), HttpStatusCode.BadRequest, "serviceorders.invalid_location");
        var checkedIn = await Ok(await app.PostAsJsonAsync($"{S}/me/visits/{visitId}/check-in", new { latitude = -23.55052, longitude = -46.633308 }));
        checkedIn.GetProperty("status").GetString().ShouldBe("InProgress");
        (await Ok(await app.GetAsync($"{S}/me/orders/{os}"))).GetProperty("status").GetString().ShouldBe("InProgress"); // chegada inicia a execução

        var signature = await Upload(app, "assinatura.png");
        var done = await Ok(await app.PostAsJsonAsync($"{S}/me/visits/{visitId}/check-out", new { latitude = -23.5506, longitude = -46.6334, notes = "Limpeza do dreno e teste de vazão.", signedBy = "Síndico Paulo", signatureFileId = signature }));
        done.GetProperty("status").GetString().ShouldBe("Done");
        done.GetProperty("checkOutLatitude").GetDouble().ShouldBe(-23.5506);

        var report = await app.GetAsync($"{S}/me/orders/{os}/pdf");
        report.StatusCode.ShouldBe(HttpStatusCode.OK);
        report.Content.Headers.ContentType!.MediaType.ShouldBe("application/pdf");
        (await report.Content.ReadAsByteArrayAsync())[..4].ShouldBe("%PDF"u8.ToArray());
        var detail = await Ok(await w.Admin.GetAsync($"{S}/{os}"));
        detail.GetProperty("visits").EnumerateArray().Single().GetProperty("signedBy").GetString().ShouldBe("Síndico Paulo");
    }

    [Fact]
    public async Task CA_SO_05_tecnico_offline_envia_checklist_com_6_fotos_e_assinatura_ao_reconectar_e_a_os_conclui()
    {
        var w = await WorldAsync();
        var tech = Guid.CreateVersion7();
        var template = (await Ok(await w.Admin.PostAsJsonAsync($"{S}/checklist-templates", new
        {
            name = "PMOC — saída",
            stage = "Exit",
            typeIds = Array.Empty<Guid>(),
            fields = new object[]
            {
                new { key = "fotos", label = "Fotos do equipamento", type = "Photo", required = true },
                new { key = "funciona", label = "Equipamento funcionando?", type = "YesNo", required = true },
                new { key = "assinatura", label = "Assinatura do cliente", type = "Signature", required = true },
            },
        }))).GetProperty("id").GetGuid();
        var os = await FieldOrder(w.Admin, "Manutenção preventiva");
        await Ok(await w.Admin.PutAsJsonAsync($"{S}/{os}", new { diagnosis = (string?)null, technicianUserId = tech, priority = "Normal", serviceAddress = "Av. Brasil, 500" }));
        var app = Technician(w.Tenant, tech);

        // Fila guardada no aparelho enquanto sem internet: ao reconectar, sobe em ordem — fotos, checklist, etapas.
        var photos = new List<Guid>();
        for (var i = 1; i <= 6; i++)
        {
            photos.Add(await Upload(app, $"foto-{i}.png"));
        }

        var signature = await Upload(app, "assinatura.png");
        async Task<HttpResponseMessage> Send(HttpMethod method, string url, object body, string key)
        {
            using var request = new HttpRequestMessage(method, url) { Content = JsonContent.Create(body) };
            request.Headers.Add("Idempotency-Key", key);
            return await app.SendAsync(request);
        }

        var checklist = new { answers = new Dictionary<string, string> { ["fotos"] = string.Join(',', photos), ["funciona"] = "yes", ["assinatura"] = signature.ToString() }, signedBy = "Ana Cliente" };
        var keys = new[] { Guid.NewGuid().ToString(), Guid.NewGuid().ToString(), Guid.NewGuid().ToString() };
        for (var attempt = 0; attempt < 2; attempt++) // a segunda volta simula o reenvio da fila após queda no meio
        {
            await Ok(await Send(HttpMethod.Put, $"{S}/me/orders/{os}/checklists/{template}", checklist, keys[0]));
            await Ok(await Send(HttpMethod.Post, $"{S}/me/orders/{os}/stage", new { status = "InProgress" }, keys[1]));
            await Ok(await Send(HttpMethod.Post, $"{S}/me/orders/{os}/stage", new { status = "Completed" }, keys[2]));
        }

        var detail = await Ok(await app.GetAsync($"{S}/me/orders/{os}"));
        detail.GetProperty("status").GetString().ShouldBe("Completed");
        var saved = detail.GetProperty("checklists").EnumerateArray().Single();
        saved.GetProperty("answers").GetProperty("fotos").GetString()!.Split(',').Length.ShouldBe(6);
        detail.GetProperty("history").EnumerateArray().Count(h => h.GetProperty("status").GetString() == "Completed").ShouldBe(1); // sem duplicar
        await Fails(await app.PostAsJsonAsync($"{S}/me/orders/{os}/stage", new { status = "Delivered" }), HttpStatusCode.Conflict, "serviceorders.invalid_transition"); // entrega é do balcão
    }

    [Fact]
    public async Task F10_BE_11_arte_aprovada_pelo_link_com_versoes_e_ajustes()
    {
        var w = await WorldAsync();
        var os = (await Ok(await w.Admin.PostAsJsonAsync(S, new { customerName = "Loja Bela", customerPhone = "11977770000", report = "Fachada em ACM com letra caixa" }))).GetProperty("id").GetGuid();
        var art1 = (await Ok(await FilesEndpointTests.UploadAsync(w.Admin, FilesEndpointTests.Png(800, 400), "arte-v1.png", "image/png", "attachment"))).GetProperty("id").GetGuid();
        var sent = await Ok(await w.Admin.PostAsJsonAsync($"{S}/{os}/proofs", new { fileId = art1, note = "Fundo azul, letras brancas" }));
        var token1 = sent.GetProperty("proofs")[0].GetProperty("token").GetString()!;
        var pub = Public(w.Host);
        var proof = await Ok(await pub.GetAsync($"{Pub}/proofs/{token1}"));
        proof.GetProperty("version").GetInt32().ShouldBe(1);
        proof.GetProperty("contentType").GetString().ShouldBe("image/png");

        await Fails(await pub.PostAsJsonAsync($"{Pub}/proofs/{token1}/decision", new { approve = false, name = "Bela" }), HttpStatusCode.BadRequest, "serviceorders.invalid_order"); // ajuste pede comentário
        (await pub.PostAsJsonAsync($"{Pub}/proofs/{token1}/decision", new { approve = false, name = "Bela", comment = "Aumentar o logo" })).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await pub.GetAsync($"{Pub}/proofs/{token1}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        var art2 = (await Ok(await FilesEndpointTests.UploadAsync(w.Admin, FilesEndpointTests.Png(800, 400), "arte-v2.png", "image/png", "attachment"))).GetProperty("id").GetGuid();
        var token2 = (await Ok(await w.Admin.PostAsJsonAsync($"{S}/{os}/proofs", new { fileId = art2 }))).GetProperty("proofs").EnumerateArray().Single(p => p.GetProperty("version").GetInt32() == 2).GetProperty("token").GetString()!;
        (await pub.PostAsJsonAsync($"{Pub}/proofs/{token2}/decision", new { approve = true, name = "Bela" })).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var detail = await Ok(await w.Admin.GetAsync($"{S}/{os}"));
        detail.GetProperty("proofs").EnumerateArray().Select(p => p.GetProperty("status").GetString()).ShouldBe(["Rejected", "Approved"]);
        detail.GetProperty("proofs")[0].GetProperty("comment").GetString().ShouldBe("Aumentar o logo");
    }

    [Fact]
    public async Task F10_FE_07_relatorio_de_os_e_comprovante_de_entrada_em_pdf()
    {
        var w = await WorldAsync();
        var tech = Guid.CreateVersion7();
        var os = await FieldOrder(w.Admin);
        await Ok(await w.Admin.PutAsJsonAsync($"{S}/{os}", new { diagnosis = "Dreno entupido", technicianUserId = tech, priority = "Normal", serviceAddress = "Rua A, 1" }));
        var item = await (await w.Admin.PostAsJsonAsync("/api/v1/catalog/items", new { name = "Limpeza de dreno", type = "Service", unit = "UN", price = 150m, trackStock = false, channels = new[] { "serviceorders" } })).Content.ReadFromJsonAsync<Guid>();
        await Ok(await w.Admin.PostAsJsonAsync($"{S}/{os}/items", new { itemId = item, quantity = 1m }));
        await Ok(await w.Admin.PostAsJsonAsync($"{S}/{os}/stage", new { status = "InProgress" }));
        await Ok(await w.Admin.PostAsJsonAsync($"{S}/{os}/stage", new { status = "Completed" }));
        await Ok(await w.Admin.PostAsJsonAsync($"{S}/{os}/deliver", new { payments = new[] { new { method = "Pix", amount = 150m } } }));
        await FieldOrder(w.Admin, "Segunda OS ainda aberta");

        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-3));
        var report = await Ok(await w.Admin.GetAsync($"{S}/reports?from={today.AddDays(-1):yyyy-MM-dd}&to={today:yyyy-MM-dd}"));
        report.GetProperty("opened").GetInt32().ShouldBe(2);
        report.GetProperty("completed").GetInt32().ShouldBe(1);
        report.GetProperty("delivered").GetInt32().ShouldBe(1);
        report.GetProperty("revenue").GetDecimal().ShouldBe(150m);
        report.GetProperty("byTechnician").EnumerateArray().Single().GetProperty("completed").GetInt32().ShouldBe(1);

        foreach (var kind in new[] { "receipt", "report" })
        {
            var pdf = await w.Admin.GetAsync($"{S}/{os}/pdf?kind={kind}");
            pdf.StatusCode.ShouldBe(HttpStatusCode.OK);
            (await pdf.Content.ReadAsByteArrayAsync())[..4].ShouldBe("%PDF"u8.ToArray());
        }
    }
}
