using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Mawi.Api.IntegrationTests.Infrastructure;
using Mawi.Infrastructure.Outbox;
using Mawi.Modules.Fiscal.Infrastructure;
using Mawi.Modules.Inventory.Infrastructure;
using Mawi.Modules.Sales.Infrastructure;
using Mawi.Modules.ServiceOrders.Domain;
using Shouldly;
using Xunit;

namespace Mawi.Api.IntegrationTests.Modules;

/// <summary>Regras de domínio da OS que dependem de datas (contratos e armazenagem).</summary>
public sealed class ServiceOrderRulesTests
{
    private static readonly Guid Tenant = Guid.CreateVersion7();

    [Fact]
    public void CA_SO_04_contrato_trimestral_de_10_01_gera_visitas_em_10_04_10_07_e_10_10_com_7_dias_de_antecedencia()
    {
        var contract = MaintenanceContract.Create(Tenant, "PMOC Loja Centro", Guid.NewGuid(), "Mercado Bom Preço", null, null, null, Guid.NewGuid(),
            "Limpeza dos filtros e medição de pressão", 3, new DateOnly(2026, 1, 10), new DateOnly(2026, 12, 31), 7, 450m).Value;

        Enumerable.Range(0, 3).Select(contract.DueDate).ShouldBe([new DateOnly(2026, 4, 10), new DateOnly(2026, 7, 10), new DateOnly(2026, 10, 10)]);
        contract.DueUntil(new DateOnly(2026, 4, 2)).ShouldBeEmpty();
        contract.DueUntil(new DateOnly(2026, 4, 3)).ShouldBe([new DateOnly(2026, 4, 10)]); // 7 dias antes

        contract.MarkGenerated();
        contract.NextDueDate.ShouldBe(new DateOnly(2026, 7, 10));
        contract.DueUntil(new DateOnly(2027, 6, 1)).ShouldBe([new DateOnly(2026, 7, 10), new DateOnly(2026, 10, 10)]); // fim do contrato em 31/12
    }

    [Fact]
    public void F10_BE_07_armazenagem_cobra_diaria_so_depois_da_carencia()
    {
        var type = ServiceOrderType.Create(Tenant, "Balcão", requiresApproval: false, dueDays: 0, warrantyDays: 30).Value;
        var done = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
        var order = ServiceOrder.Open(Tenant, 1, type, null, "Cliente", "11999990000", null, null, "Não liga", ServiceOrderPriority.Normal, null, null, null, done.AddDays(-2)).Value;
        order.ChangeStage(ServiceOrderStatus.InProgress, null, done.AddDays(-1), null).IsSuccess.ShouldBeTrue();
        order.ChangeStage(ServiceOrderStatus.Completed, null, done, null).IsSuccess.ShouldBeTrue();

        order.StorageFeeAt(done.AddDays(30), 30, 5m).ShouldBe(0m);
        order.StorageFeeAt(done.AddDays(40), 30, 5m).ShouldBe(50m);
        order.StorageFeeAt(done.AddDays(40), 30, 0m).ShouldBe(0m); // sem diária configurada, não cobra
    }
}

[Collection(ApiCollection.Name)]
public sealed class ServiceOrdersExtraTests(ApiFixture fixture)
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

    private HttpClient Public(string host)
    {
        var c = fixture.Factory.CreateClient();
        c.DefaultRequestHeaders.Host = host;
        return c;
    }

    private async Task<World> WorldAsync()
    {
        var tenant = Guid.CreateVersion7();
        var a = fixture.Factory.ClientFor(tenant, "*");
        var host = $"oficina-{Guid.NewGuid():N}.mawi.test";
        (await a.PutAsJsonAsync("/api/v1/storefront", new { name = "Oficina Teste", type = "Ecommerce", primaryDomain = host })).EnsureSuccessStatusCode();
        (await a.PostAsync("/api/v1/storefront/publish", null)).EnsureSuccessStatusCode();
        return new World(tenant, host, a);
    }

    private async Task DrainAsync()
    {
        var scopes = fixture.Factory.Services.GetRequiredService<IServiceScopeFactory>();
        for (var i = 0; i < 40; i++)
        {
            var n = await OutboxProcessor<SalesDbContext>.ProcessBatchAsync(scopes, NullLogger.Instance, CancellationToken.None)
                + await OutboxProcessor<FiscalDbContext>.ProcessBatchAsync(scopes, NullLogger.Instance, CancellationToken.None)
                + await OutboxProcessor<InventoryDbContext>.ProcessBatchAsync(scopes, NullLogger.Instance, CancellationToken.None);
            if (n == 0)
            {
                break;
            }
        }
    }

    private static async Task<Guid> Service(HttpClient a, string name, decimal price) =>
        await (await a.PostAsJsonAsync("/api/v1/catalog/items", new { name, type = "Service", unit = "UN", price, trackStock = false, channels = new[] { "serviceorders" } })).Content.ReadFromJsonAsync<Guid>();

    private static async Task<Guid> Part(HttpClient a, string name, decimal price, decimal stock)
    {
        var fiscal = new { ncm = "84159090", cest = (string?)null, cfop = "5102", origin = 0, taxCode = "102", serviceCode = (string?)null, cbsIbsClass = (string?)null };
        var id = await (await a.PostAsJsonAsync("/api/v1/catalog/items", new { type = "Product", name, sku = $"P{Guid.NewGuid():N}"[..12], price, unit = "UN", trackStock = true, fiscal })).Content.ReadFromJsonAsync<Guid>();
        if (stock > 0)
        {
            (await a.PostAsJsonAsync("/api/v1/inventory/movements", new { itemId = id, kind = "InitialBalance", quantity = stock, unitCost = price / 2 })).EnsureSuccessStatusCode();
        }

        return id;
    }

    private static async Task<Guid> NoApprovalType(HttpClient a, int warrantyDays = 90) =>
        (await Ok(await a.PostAsJsonAsync($"{S}/types", new { name = $"Balcão {Guid.NewGuid():N}"[..14], requiresApproval = false, defaultDueDays = 0, warrantyDays }))).GetProperty("id").GetGuid();

    private static async Task<JsonElement> Open(HttpClient a, object body) => await Ok(await a.PostAsJsonAsync(S, body));

    private static async Task<JsonElement> Add(HttpClient a, Guid os, Guid item, decimal quantity = 1m) => await Ok(await a.PostAsJsonAsync($"{S}/{os}/items", new { itemId = item, quantity }));

    private static Task<HttpResponseMessage> Stage(HttpClient a, Guid os, string status) => a.PostAsJsonAsync($"{S}/{os}/stage", new { status });

    private static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();

    [Fact]
    public async Task CA_SO_04_contrato_gera_a_os_preventiva_na_antecedencia_uma_unica_vez()
    {
        var w = await WorldAsync();
        var customer = await (await w.Admin.PostAsJsonAsync("/api/v1/customers", new { type = "Company", name = "Mercado Bom Preço", phone = "1133334444" })).Content.ReadFromJsonAsync<Guid>();
        var start = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-3)).AddMonths(-3).AddDays(5); // 1ª visita daqui a 5 dias
        var contract = await Ok(await w.Admin.PostAsJsonAsync($"{S}/contracts", new { name = "PMOC trimestral", customerId = customer, services = "Limpeza de filtros e medição", intervalMonths = 3, startDate = start, leadDays = 7, value = 450m }));
        contract.GetProperty("nextDueDate").GetString().ShouldBe(start.AddMonths(3).ToString("yyyy-MM-dd"));

        (await Ok(await w.Admin.PostAsync($"{S}/contracts/generate", null))).GetInt32().ShouldBe(1);
        (await Ok(await w.Admin.PostAsync($"{S}/contracts/generate", null))).GetInt32().ShouldBe(0); // idempotente

        var os = (await Ok(await w.Admin.GetAsync($"{S}?customerId={customer}"))).EnumerateArray().Single();
        var detail = await Ok(await w.Admin.GetAsync($"{S}/{Id(os)}"));
        detail.GetProperty("contractId").GetGuid().ShouldBe(Id(contract));
        detail.GetProperty("source").GetString().ShouldBe("contract");
        DateOnly.FromDateTime(detail.GetProperty("dueAt").GetDateTimeOffset().ToOffset(TimeSpan.FromHours(-3)).DateTime).ShouldBe(start.AddMonths(3)); // agendamento sugerido na data da visita
        detail.GetProperty("report").GetString()!.ShouldContain("Limpeza de filtros");
        (await Ok(await w.Admin.GetAsync($"{S}/contracts"))).EnumerateArray().Single().GetProperty("generated").GetInt32().ShouldBe(1);
    }

    [Fact]
    public async Task CA_SO_06_os_com_300_em_pecas_e_200_em_servicos_emite_nfe_de_300_e_nfse_de_200_ao_pagar()
    {
        var w = await WorldAsync();
        await Ok(await w.Admin.PostAsync("/api/v1/fiscal/rules/presets", null));
        var compressor = await Part(w.Admin, "Compressor 9000 BTUs", 300m, stock: 2m);
        var labor = await Service(w.Admin, "Instalação do compressor", 200m);
        var os = Id(await Open(w.Admin, new { customerName = "Carlos Cliente", customerPhone = "11977776666", report = "Ar não gela" }));
        await Add(w.Admin, os, compressor);
        var detail = await Add(w.Admin, os, labor);
        await Ok(await w.Admin.PostAsync($"{S}/{os}/quote", null));
        await Ok(await w.Admin.PostAsJsonAsync($"{S}/{os}/decision", new { approvedItemIds = detail.GetProperty("items").EnumerateArray().Select(Id).ToArray(), approvedBy = "Carlos no balcão" }));
        await Ok(await Stage(w.Admin, os, "InProgress"));
        var part = detail.GetProperty("items").EnumerateArray().Single(i => i.GetProperty("kind").GetString() == "Part");
        await Ok(await w.Admin.PostAsync($"{S}/{os}/items/{Id(part)}/apply", null));
        await Ok(await Stage(w.Admin, os, "Completed"));

        var delivered = await Ok(await w.Admin.PostAsJsonAsync($"{S}/{os}/deliver", new { payments = new[] { new { method = "Pix", amount = 500m } }, issueInvoices = true, recipientDocument = "529.982.247-25" }));
        await DrainAsync();
        var docs = (await Ok(await w.Admin.GetAsync($"/api/v1/fiscal/orders/{delivered.GetProperty("orderId").GetGuid()}/documents"))).EnumerateArray().ToList();
        docs.Select(d => (d.GetProperty("type").GetString(), d.GetProperty("total").GetDecimal())).OrderBy(x => x.Item1).ShouldBe([("Nfe", 300m), ("Nfse", 200m)]);
        docs.ShouldAllBe(d => d.GetProperty("status").GetString() == "Authorized");
    }

    [Fact]
    public async Task F10_BE_06_orcamento_complementar_na_execucao_e_apontamento_de_horas()
    {
        var w = await WorldAsync();
        var os = Id(await Open(w.Admin, new { customerName = "Dora Cliente", customerPhone = "11955554444", report = "Revisão" }));
        var first = await Add(w.Admin, os, await Service(w.Admin, "Revisão completa", 300m));
        await Ok(await w.Admin.PostAsync($"{S}/{os}/quote", null));
        await Ok(await w.Admin.PostAsJsonAsync($"{S}/{os}/decision", new { approvedItemIds = first.GetProperty("items").EnumerateArray().Select(Id).ToArray(), approvedBy = "Dora" }));
        await Ok(await Stage(w.Admin, os, "InProgress"));

        // Horas: um apontamento aberto por técnico.
        await Ok(await w.Admin.PostAsync($"{S}/{os}/timer/start", null));
        await Fails(await w.Admin.PostAsync($"{S}/{os}/timer/start", null), HttpStatusCode.Conflict, "serviceorders.timer_running");

        // Serviço extra descoberto na execução: entra como complementar e não conclui sem decisão.
        var extra = await Add(w.Admin, os, await Service(w.Admin, "Troca da correia", 180m));
        var extraItem = extra.GetProperty("items").EnumerateArray().Single(i => i.GetProperty("description").GetString() == "Troca da correia");
        extraItem.GetProperty("status").GetString().ShouldBe("Proposed");
        extraItem.GetProperty("complementary").GetBoolean().ShouldBeTrue();
        extra.GetProperty("status").GetString().ShouldBe("InProgress");
        await Fails(await Stage(w.Admin, os, "Completed"), HttpStatusCode.Conflict, "serviceorders.invalid_transition");

        var sent = await Ok(await w.Admin.PostAsync($"{S}/{os}/quote", null));
        sent.GetProperty("status").GetString().ShouldBe("QuoteSent");
        sent.GetProperty("resumeStatus").GetString().ShouldBe("InProgress");
        var quote = await Ok(await Public(w.Host).GetAsync($"{Pub}/quotes/{sent.GetProperty("quoteToken").GetString()}"));
        quote.GetProperty("complementary").GetBoolean().ShouldBeTrue();
        quote.GetProperty("alreadyApproved").GetDecimal().ShouldBe(300m);
        quote.GetProperty("items").EnumerateArray().Single().GetProperty("description").GetString().ShouldBe("Troca da correia");
        (await Public(w.Host).PostAsJsonAsync($"{Pub}/quotes/{sent.GetProperty("quoteToken").GetString()}/decision", new { version = quote.GetProperty("version").GetInt32(), approvedItemIds = new[] { Id(extraItem) }, approverName = "Dora" })).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var back = await Ok(await w.Admin.GetAsync($"{S}/{os}"));
        back.GetProperty("status").GetString().ShouldBe("InProgress"); // volta para a execução
        back.GetProperty("total").GetDecimal().ShouldBe(480m);
        back.GetProperty("items").EnumerateArray().ShouldAllBe(i => i.GetProperty("status").GetString() == "Approved");

        await Ok(await w.Admin.PostAsync($"{S}/{os}/timer/stop", null));
        var done = await Ok(await Stage(w.Admin, os, "Completed"));
        var entry = done.GetProperty("timeEntries").EnumerateArray().Single();
        entry.GetProperty("endedAt").ValueKind.ShouldBe(JsonValueKind.String);
        done.GetProperty("workedMinutes").GetInt32().ShouldBeGreaterThanOrEqualTo(0);
    }

    [Fact]
    public async Task F10_BE_07_os_de_garantia_vinculada_nao_cobra_itens_cobertos()
    {
        var w = await WorldAsync();
        var type = await NoApprovalType(w.Admin, warrantyDays: 90);
        var original = Id(await Open(w.Admin, new { typeId = type, customerName = "Eva Cliente", customerPhone = "11944443333", report = "Troca de display" }));
        await Add(w.Admin, original, await Service(w.Admin, "Troca de display", 250m));
        await Ok(await Stage(w.Admin, original, "InProgress"));
        await Ok(await Stage(w.Admin, original, "Completed"));
        await Fails(await w.Admin.PostAsJsonAsync($"{S}/{original}/warranty-claim", new { report = "x" }), HttpStatusCode.BadRequest, "serviceorders.not_under_warranty"); // ainda não entregue
        var first = await Ok(await w.Admin.PostAsJsonAsync($"{S}/{original}/deliver", new { payments = new[] { new { method = "Pix", amount = 250m } } }));

        var claim = await Ok(await w.Admin.PostAsJsonAsync($"{S}/{original}/warranty-claim", new { report = "Display com manchas depois de 20 dias" }));
        claim.GetProperty("warrantyOfId").GetGuid().ShouldBe(original);
        claim.GetProperty("warrantyOfNumber").GetInt64().ShouldBe(first.GetProperty("number").GetInt64());
        claim.GetProperty("requiresApproval").GetBoolean().ShouldBeFalse();
        claim.GetProperty("priority").GetString().ShouldBe("High");
        var withItem = await Add(w.Admin, Id(claim), await Service(w.Admin, "Troca de display (garantia)", 250m));
        var item = withItem.GetProperty("items").EnumerateArray().Single();
        item.GetProperty("covered").GetBoolean().ShouldBeTrue();
        item.GetProperty("unitPrice").GetDecimal().ShouldBe(0m);
        withItem.GetProperty("total").GetDecimal().ShouldBe(0m);

        await Ok(await Stage(w.Admin, Id(claim), "InProgress"));
        await Ok(await Stage(w.Admin, Id(claim), "Completed"));
        var delivered = await Ok(await w.Admin.PostAsJsonAsync($"{S}/{Id(claim)}/deliver", new { payments = Array.Empty<object>() }));
        delivered.GetProperty("orderId").ValueKind.ShouldBe(JsonValueKind.Null); // nada a cobrar
    }

    [Fact]
    public async Task F10_BE_03_checklist_de_entrada_com_obrigatorios_foto_e_assinatura()
    {
        var w = await WorldAsync();
        var type = await NoApprovalType(w.Admin);
        var otherType = await NoApprovalType(w.Admin);
        var template = await Ok(await w.Admin.PostAsJsonAsync($"{S}/checklist-templates", new
        {
            name = "Entrada do veículo",
            stage = "Entry",
            typeIds = new[] { type },
            fields = new object[]
            {
                new { key = "km", label = "Km atual", type = "Number", required = true },
                new { key = "fuel", label = "Combustível ok?", type = "YesNo", required = true },
                new { key = "damage", label = "Avarias", type = "Damage", required = false },
                new { key = "photos", label = "Fotos", type = "Photo", required = true },
                new { key = "sign", label = "Assinatura do cliente", type = "Signature", required = true },
            },
        }));
        var os = Id(await Open(w.Admin, new { typeId = type, customerName = "Fábio Cliente", customerPhone = "11933332222", report = "Barulho no freio" }));
        var photo = (await Ok(await FilesEndpointTests.UploadAsync(w.Admin, FilesEndpointTests.Png(800, 600), "frente.png", "image/png", "service_order_photo"))).GetProperty("id").GetGuid();
        var signature = (await Ok(await FilesEndpointTests.UploadAsync(w.Admin, FilesEndpointTests.Png(400, 150), "assinatura.png", "image/png", "service_order_photo"))).GetProperty("id").GetGuid();
        var wrong = (await Ok(await FilesEndpointTests.UploadAsync(w.Admin, FilesEndpointTests.Png(400, 400), "produto.png", "image/png"))).GetProperty("id").GetGuid();
        var url = $"{S}/{os}/checklists/{Id(template)}";

        await Fails(await w.Admin.PutAsJsonAsync(url, new { answers = new Dictionary<string, string> { ["km"] = "52300", ["fuel"] = "yes" } }), HttpStatusCode.BadRequest, "serviceorders.checklist_incomplete");
        await Fails(await w.Admin.PutAsJsonAsync(url, new { answers = new Dictionary<string, string> { ["km"] = "52300", ["fuel"] = "yes", ["photos"] = $"{wrong}", ["sign"] = $"{signature}" } }), HttpStatusCode.BadRequest, "serviceorders.checklist_incomplete");
        var saved = await Ok(await w.Admin.PutAsJsonAsync(url, new { answers = new Dictionary<string, string> { ["km"] = "52300", ["fuel"] = "yes", ["damage"] = "front-left,rear", ["photos"] = $"{photo}", ["sign"] = $"{signature}", ["extra"] = "ignorado" }, signedBy = "Fábio" }));
        var checklist = saved.GetProperty("checklists").EnumerateArray().Single();
        checklist.GetProperty("stage").GetString().ShouldBe("Entry");
        checklist.GetProperty("answers").GetProperty("damage").GetString().ShouldBe("front-left,rear");
        checklist.GetProperty("answers").TryGetProperty("extra", out _).ShouldBeFalse();
        saved.GetProperty("files").TryGetProperty(photo.ToString(), out _).ShouldBeTrue();

        // Modelo restrito a outro tipo de OS não vale nesta.
        var other = Id(await Open(w.Admin, new { typeId = otherType, customerName = "Gil", customerPhone = "11922221111", report = "x" }));
        (await w.Admin.PutAsJsonAsync($"{S}/{other}/checklists/{Id(template)}", new { answers = new Dictionary<string, string>() })).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task F10_BE_12_chamado_publico_abre_os_com_anti_spam()
    {
        var w = await WorldAsync();
        var pub = Public(w.Host);
        await Fails(await pub.PostAsJsonAsync($"{Pub}/requests", new { name = "Robô", phone = "11911112222", report = "spam", website = "http://spam.test" }), HttpStatusCode.BadRequest, "serviceorders.invalid_order");

        var created = await Ok(await pub.PostAsJsonAsync($"{Pub}/requests", new { name = "Helena Cliente", phone = "(11) 91111-2222", asset = "Split 12000 BTUs", report = "Pingando água na sala" }));
        var tracking = await Ok(await pub.GetAsync($"{Pub}/tracking/{created.GetProperty("trackingToken").GetString()}"));
        tracking.GetProperty("status").GetString().ShouldBe("Open");
        var os = (await Ok(await w.Admin.GetAsync($"{S}?q=Helena"))).EnumerateArray().Single();
        var detail = await Ok(await w.Admin.GetAsync($"{S}/{Id(os)}"));
        detail.GetProperty("source").GetString().ShouldBe("public");
        detail.GetProperty("report").GetString().ShouldBe("[Split 12000 BTUs] Pingando água na sala");

        await Ok(await pub.PostAsJsonAsync($"{Pub}/requests", new { name = "Helena Cliente", phone = "11911112222", report = "De novo" }));
        await Ok(await pub.PostAsJsonAsync($"{Pub}/requests", new { name = "Helena Cliente", phone = "11911112222", report = "De novo 2" }));
        await Fails(await pub.PostAsJsonAsync($"{Pub}/requests", new { name = "Helena Cliente", phone = "11911112222", report = "De novo 3" }), HttpStatusCode.BadRequest, "serviceorders.too_many_requests");

        await Ok(await w.Admin.PutAsJsonAsync($"{S}/settings", new { storageGraceDays = 30, storageFeePerDay = 0m, readyNotice = true, publicRequests = false }));
        (await pub.PostAsJsonAsync($"{Pub}/requests", new { name = "Ivo", phone = "11900001111", report = "x" })).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task F10_BE_05_peca_que_chega_no_estoque_avisa_a_os_aguardando_peca()
    {
        var w = await WorldAsync();
        var type = await NoApprovalType(w.Admin);
        var part = await Part(w.Admin, "Placa de controle", 180m, stock: 0m);
        var os = Id(await Open(w.Admin, new { typeId = type, customerName = "Júlio Cliente", customerPhone = "11988880000", report = "Não liga" }));
        var added = await Add(w.Admin, os, part);
        added.GetProperty("items")[0].GetProperty("reserved").GetBoolean().ShouldBeFalse(); // sem saldo, sem reserva
        await Ok(await Stage(w.Admin, os, "InProgress"));
        await Ok(await Stage(w.Admin, os, "WaitingParts"));
        await DrainAsync();

        (await w.Admin.PostAsJsonAsync("/api/v1/inventory/movements", new { itemId = part, kind = "PurchaseIn", quantity = 1, unitCost = 90m })).EnsureSuccessStatusCode();
        await DrainAsync();

        var detail = await Ok(await w.Admin.GetAsync($"{S}/{os}"));
        detail.GetProperty("partsArrivedAt").ValueKind.ShouldBe(JsonValueKind.String);
        detail.GetProperty("history").EnumerateArray().Last().GetProperty("note").GetString()!.ShouldContain("Placa de controle");
        (await Ok(await w.Admin.GetAsync(S))).EnumerateArray().Single(o => Id(o) == os).GetProperty("partsArrived").GetBoolean().ShouldBeTrue();

        // Retomar a execução limpa o aviso; a peça é aplicada com o saldo que chegou.
        await Ok(await Stage(w.Admin, os, "InProgress"));
        var applied = await Ok(await w.Admin.PostAsync($"{S}/{os}/items/{added.GetProperty("items")[0].GetProperty("id").GetGuid()}/apply", null));
        applied.GetProperty("partsArrivedAt").ValueKind.ShouldBe(JsonValueKind.Null);
    }
}
