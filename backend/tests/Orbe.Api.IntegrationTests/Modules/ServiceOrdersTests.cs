using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Orbe.Api.IntegrationTests.Infrastructure;
using Shouldly;
using Xunit;

namespace Orbe.Api.IntegrationTests.Modules;

[Collection(ApiCollection.Name)]
public sealed class ServiceOrdersTests(ApiFixture fixture)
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
        var host = $"assistencia-{Guid.NewGuid():N}.orbe.test";
        (await a.PutAsJsonAsync("/api/v1/storefront", new { name = "Assistência Teste", type = "Ecommerce", primaryDomain = host })).EnsureSuccessStatusCode();
        (await a.PostAsync("/api/v1/storefront/publish", null)).EnsureSuccessStatusCode();
        return new World(tenant, host, a);
    }

    private static async Task<Guid> Service(HttpClient a, string name, decimal price) =>
        await (await a.PostAsJsonAsync("/api/v1/catalog/items", new { name, type = "Service", unit = "UN", price, trackStock = false, channels = new[] { "serviceorders" } })).Content.ReadFromJsonAsync<Guid>();

    private static async Task<Guid> Part(HttpClient a, string name, decimal price, decimal stock)
    {
        var id = await (await a.PostAsJsonAsync("/api/v1/catalog/items", new { type = "Product", name, sku = $"P{Guid.NewGuid():N}"[..12], price, unit = "UN", trackStock = true })).Content.ReadFromJsonAsync<Guid>();
        if (stock > 0)
        {
            (await a.PostAsJsonAsync("/api/v1/inventory/movements", new { itemId = id, kind = "InitialBalance", quantity = stock, unitCost = price / 2 })).EnsureSuccessStatusCode();
        }

        return id;
    }

    private static async Task<JsonElement> Open(HttpClient a, object body) => await Ok(await a.PostAsJsonAsync(S, body));

    private static async Task<JsonElement> AddItem(HttpClient a, Guid os, Guid item, decimal quantity = 1m, string? group = null) =>
        await Ok(await a.PostAsJsonAsync($"{S}/{os}/items", new { itemId = item, quantity, optionGroup = group }));

    private static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();

    private static decimal StockOf(JsonElement page) => page.GetProperty("items")[0].GetProperty("onHand").GetDecimal();

    [Fact]
    public async Task CA_SO_01_busca_pela_placa_mostra_veiculo_cliente_e_historico_e_abre_os_preenchida()
    {
        var w = await WorldAsync();
        var customer = await (await w.Admin.PostAsJsonAsync("/api/v1/customers", new { type = "Individual", name = "Marcos Motorista", phone = "11987651234" })).Content.ReadFromJsonAsync<Guid>();
        var asset = await (await w.Admin.PostAsJsonAsync($"/api/v1/customers/{customer}/assets", new { assetType = "vehicle", name = "Onix branco", fields = new Dictionary<string, string> { ["plate"] = "ABC1D23", ["make"] = "Chevrolet" } })).Content.ReadFromJsonAsync<Guid>();
        for (var i = 0; i < 3; i++)
        {
            await Open(w.Admin, new { customerId = customer, assetId = asset, report = $"Revisão {i + 1}" });
        }

        // A busca do cliente encontra pela placa; o histórico do veículo traz as 3 OS anteriores.
        var found = await Ok(await w.Admin.GetAsync("/api/v1/customers?q=ABC1D23"));
        found.GetProperty("items").EnumerateArray().Single().GetProperty("id").GetGuid().ShouldBe(customer);
        var history = await Ok(await w.Admin.GetAsync($"{S}?assetId={asset}"));
        history.GetArrayLength().ShouldBe(3);
        (await Ok(await w.Admin.GetAsync($"{S}?q=ABC1D23"))).GetArrayLength().ShouldBe(3);

        // Nova OS a partir do resultado: cliente e veículo preenchidos pelo servidor.
        var os = await Open(w.Admin, new { customerId = customer, assetId = asset, report = "Barulho na suspensão" });
        os.GetProperty("customerName").GetString().ShouldBe("Marcos Motorista");
        os.GetProperty("customerPhone").GetString().ShouldBe("5511987651234");
        os.GetProperty("assetLabel").GetString().ShouldBe("Onix branco · ABC1D23");
        os.GetProperty("number").GetInt64().ShouldBe(4);
        os.GetProperty("status").GetString().ShouldBe("Open");

        // Ativo de outro cliente não entra na OS.
        var other = await (await w.Admin.PostAsJsonAsync("/api/v1/customers", new { type = "Individual", name = "Outra Pessoa", phone = "11911112222" })).Content.ReadFromJsonAsync<Guid>();
        (await w.Admin.PostAsJsonAsync(S, new { customerId = other, assetId = asset, report = "x" })).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task CA_SO_02_cliente_aprova_3_de_4_itens_pelo_link_e_o_reprovado_nao_e_executado()
    {
        var w = await WorldAsync();
        var os = Id(await Open(w.Admin, new { customerName = "Paula Cliente", customerPhone = "11977776666", report = "Notebook não liga" }));
        var items = new[] { ("Diagnóstico", 80m), ("Troca de fonte", 250m), ("Limpeza interna", 120m), ("Troca de teclado", 300m) };
        JsonElement detail = default;
        foreach (var (name, price) in items)
        {
            detail = await AddItem(w.Admin, os, await Service(w.Admin, name, price));
        }

        // RN-SO-01: tipo com aprovação não executa sem orçamento aprovado.
        await Fails(await w.Admin.PostAsJsonAsync($"{S}/{os}/stage", new { status = "InProgress" }), HttpStatusCode.Conflict, "serviceorders.invalid_transition");

        var sent = await Ok(await w.Admin.PostAsync($"{S}/{os}/quote", null));
        sent.GetProperty("status").GetString().ShouldBe("QuoteSent");
        var token = sent.GetProperty("quoteToken").GetString()!;
        var pub = Public(w.Host);
        var quote = await Ok(await pub.GetAsync($"{Pub}/quotes/{token}"));
        quote.GetProperty("items").GetArrayLength().ShouldBe(4);
        quote.GetProperty("customerName").GetString().ShouldBe("Paula");
        var ids = quote.GetProperty("items").EnumerateArray().ToDictionary(i => i.GetProperty("description").GetString()!, i => i.GetProperty("id").GetGuid());

        // Versão antiga não decide; a atual aprova 3 dos 4.
        await Fails(await pub.PostAsJsonAsync($"{Pub}/quotes/{token}/decision", new { version = 0, approvedItemIds = ids.Values.ToArray(), approverName = "Paula" }), HttpStatusCode.Conflict, "serviceorders.quote_outdated");
        var approved = new[] { ids["Diagnóstico"], ids["Troca de fonte"], ids["Limpeza interna"] };
        (await pub.PostAsJsonAsync($"{Pub}/quotes/{token}/decision", new { version = quote.GetProperty("version").GetInt32(), approvedItemIds = approved, approverName = "Paula Cliente" })).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        detail = await Ok(await w.Admin.GetAsync($"{S}/{os}"));
        detail.GetProperty("status").GetString().ShouldBe("Approved");
        detail.GetProperty("total").GetDecimal().ShouldBe(450m);
        detail.GetProperty("approvedBy").GetString().ShouldBe("Paula Cliente (link)");
        var rejected = detail.GetProperty("items").EnumerateArray().Single(i => i.GetProperty("id").GetGuid() == ids["Troca de teclado"]);
        rejected.GetProperty("status").GetString().ShouldBe("Rejected");

        // O link não aceita uma segunda decisão; o item reprovado não entra na cobrança.
        (await pub.GetAsync($"{Pub}/quotes/{token}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        await Ok(await w.Admin.PostAsJsonAsync($"{S}/{os}/stage", new { status = "InProgress" }));
        await Ok(await w.Admin.PostAsJsonAsync($"{S}/{os}/stage", new { status = "Completed" }));
        await Fails(await w.Admin.PostAsJsonAsync($"{S}/{os}/deliver", new { payments = new[] { new { method = "Pix", amount = 750m } } }), HttpStatusCode.BadRequest, "serviceorders.payment_required");
        var delivered = await Ok(await w.Admin.PostAsJsonAsync($"{S}/{os}/deliver", new { payments = new[] { new { method = "Pix", amount = 450m } } }));
        delivered.GetProperty("status").GetString().ShouldBe("Delivered");
        delivered.GetProperty("warrantyUntil").ValueKind.ShouldBe(JsonValueKind.String);
        var sale = await Ok(await w.Admin.GetAsync($"/api/v1/sales/orders/{delivered.GetProperty("orderId").GetGuid()}"));
        sale.GetProperty("total").GetDecimal().ShouldBe(450m);
        sale.GetProperty("channel").GetString().ShouldBe("ServiceOrder");
        sale.GetProperty("lines").GetArrayLength().ShouldBe(3);

        // Acompanhamento público sem dados internos.
        var tracking = await Ok(await pub.GetAsync($"{Pub}/tracking/{delivered.GetProperty("trackingToken").GetString()}"));
        tracking.GetProperty("status").GetString().ShouldBe("Delivered");
        tracking.GetProperty("history").EnumerateArray().ShouldAllBe(h => h.GetProperty("note").ValueKind == JsonValueKind.Null);
    }

    [Fact]
    public async Task CA_SO_03_aplicar_peca_baixa_1_unidade_do_estoque_com_movimento_da_os()
    {
        var w = await WorldAsync();
        var screen = await Part(w.Admin, "Tela iPhone 11", 400m, stock: 3m);
        var labor = await Service(w.Admin, "Mão de obra troca de tela", 150m);
        var os = Id(await Open(w.Admin, new { customerName = "Rui Cliente", customerPhone = "11966665555", report = "Tela trincada" }));
        await AddItem(w.Admin, os, screen);
        var detail = await AddItem(w.Admin, os, labor);
        var part = detail.GetProperty("items").EnumerateArray().Single(i => i.GetProperty("kind").GetString() == "Part");
        part.GetProperty("unitPrice").GetDecimal().ShouldBe(400m);
        detail.GetProperty("items").EnumerateArray().Single(i => i.GetProperty("kind").GetString() == "Labor").GetProperty("unitPrice").GetDecimal().ShouldBe(150m);

        await Ok(await w.Admin.PostAsync($"{S}/{os}/quote", null));
        await Ok(await w.Admin.PostAsJsonAsync($"{S}/{os}/decision", new { approvedItemIds = detail.GetProperty("items").EnumerateArray().Select(Id).ToArray(), approvedBy = "Rui por telefone" }));
        var reserved = await Ok(await w.Admin.GetAsync($"/api/v1/inventory/stock?itemId={screen}"));
        reserved.GetProperty("items")[0].GetProperty("available").GetDecimal().ShouldBe(2m); // reservada na aprovação

        // Só aplica com a OS em execução; não conclui com peça aprovada pendente.
        await Fails(await w.Admin.PostAsync($"{S}/{os}/items/{Id(part)}/apply", null), HttpStatusCode.Conflict, "serviceorders.cannot_apply");
        await Ok(await w.Admin.PostAsJsonAsync($"{S}/{os}/stage", new { status = "InProgress" }));
        await Fails(await w.Admin.PostAsJsonAsync($"{S}/{os}/stage", new { status = "Completed" }), HttpStatusCode.Conflict, "serviceorders.invalid_transition");

        var applied = await Ok(await w.Admin.PostAsync($"{S}/{os}/items/{Id(part)}/apply", null));
        applied.GetProperty("items").EnumerateArray().Single(i => i.GetProperty("id").GetGuid() == Id(part)).GetProperty("applied").GetBoolean().ShouldBeTrue();
        var stock = await Ok(await w.Admin.GetAsync($"/api/v1/inventory/stock?itemId={screen}"));
        StockOf(stock).ShouldBe(2m);
        stock.GetProperty("items")[0].GetProperty("available").GetDecimal().ShouldBe(2m); // reserva liberada
        var kardex = await Ok(await w.Admin.GetAsync($"/api/v1/inventory/kardex/{screen}"));
        kardex.GetProperty("items")[0].GetProperty("documentType").GetString().ShouldBe("service_order");
        await Fails(await w.Admin.PostAsync($"{S}/{os}/items/{Id(part)}/apply", null), HttpStatusCode.Conflict, "serviceorders.cannot_apply");

        // Na entrega a venda não baixa a peça de novo.
        await Ok(await w.Admin.PostAsJsonAsync($"{S}/{os}/stage", new { status = "Completed" }));
        await Ok(await w.Admin.PostAsJsonAsync($"{S}/{os}/deliver", new { payments = new[] { new { method = "Cash", amount = 550m, received = 600m } } }));
        StockOf(await Ok(await w.Admin.GetAsync($"/api/v1/inventory/stock?itemId={screen}"))).ShouldBe(2m);
    }

    [Fact]
    public async Task RN_SO_02_opcoes_do_mesmo_grupo_e_mudanca_de_itens_reabre_o_orcamento()
    {
        var w = await WorldAsync();
        var os = Id(await Open(w.Admin, new { customerName = "Ana Cliente", customerPhone = "11955554444", report = "Bateria viciada" }));
        await AddItem(w.Admin, os, await Service(w.Admin, "Bateria original", 350m), group: "bateria");
        var detail = await AddItem(w.Admin, os, await Service(w.Admin, "Bateria paralela", 180m), group: "bateria");
        var first = await Ok(await w.Admin.PostAsync($"{S}/{os}/quote", null));
        var all = detail.GetProperty("items").EnumerateArray().Select(Id).ToArray();
        var pub = Public(w.Host);
        await Fails(await pub.PostAsJsonAsync($"{Pub}/quotes/{first.GetProperty("quoteToken").GetString()}/decision", new { version = 1, approvedItemIds = all, approverName = "Ana" }), HttpStatusCode.BadRequest, "serviceorders.one_option");

        // Item novo invalida o link anterior e gera nova versão.
        await AddItem(w.Admin, os, await Service(w.Admin, "Película", 40m));
        (await pub.GetAsync($"{Pub}/quotes/{first.GetProperty("quoteToken").GetString()}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var second = await Ok(await w.Admin.PostAsync($"{S}/{os}/quote", null));
        second.GetProperty("quoteVersion").GetInt32().ShouldBe(2);

        // Recusa total: OS reprovada é devolvida sem cobrança.
        await Ok(await w.Admin.PostAsJsonAsync($"{S}/{os}/decision", new { approvedItemIds = Array.Empty<Guid>(), approvedBy = "Ana no balcão" }));
        var back = await Ok(await w.Admin.PostAsJsonAsync($"{S}/{os}/deliver", new { payments = Array.Empty<object>() }));
        back.GetProperty("status").GetString().ShouldBe("Delivered");
        back.GetProperty("orderId").ValueKind.ShouldBe(JsonValueKind.Null);
        back.GetProperty("warrantyUntil").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task RN_SO_05_ativo_na_garantia_avisa_e_cancelamento_libera_reserva()
    {
        var w = await WorldAsync();
        var customer = await (await w.Admin.PostAsJsonAsync("/api/v1/customers", new { type = "Individual", name = "Léo Cliente", phone = "11944443333" })).Content.ReadFromJsonAsync<Guid>();
        var phone = await (await w.Admin.PostAsJsonAsync($"/api/v1/customers/{customer}/assets", new { assetType = "device", name = "Galaxy S22", fields = new Dictionary<string, string> { ["serial"] = "356789012345678", ["unlock"] = "1234" } })).Content.ReadFromJsonAsync<Guid>();
        var type = Id(await Ok(await w.Admin.PostAsJsonAsync($"{S}/types", new { name = "Balcão rápido", requiresApproval = false, defaultDueDays = 0, warrantyDays = 30 })));

        var first = await Open(w.Admin, new { typeId = type, customerId = customer, assetId = phone, report = "Troca de conector" });
        first.GetProperty("assetLabel").GetString().ShouldBe("Galaxy S22 · 356789012345678");
        first.GetRawText().ShouldNotContain("1234\""); // senha do aparelho não sai do cadastro
        var connector = await Service(w.Admin, "Troca de conector", 120m);
        var withItem = await AddItem(w.Admin, Id(first), connector);
        withItem.GetProperty("items")[0].GetProperty("status").GetString().ShouldBe("Approved"); // tipo sem aprovação
        await Ok(await w.Admin.PostAsJsonAsync($"{S}/{Id(first)}/stage", new { status = "InProgress" }));
        await Ok(await w.Admin.PostAsJsonAsync($"{S}/{Id(first)}/stage", new { status = "Completed" }));
        await Ok(await w.Admin.PostAsJsonAsync($"{S}/{Id(first)}/deliver", new { payments = new[] { new { method = "Pix", amount = 120m } } }));

        var withApproval = Id(await Ok(await w.Admin.PostAsJsonAsync($"{S}/types", new { name = "Garantia", requiresApproval = true, defaultDueDays = 2, warrantyDays = 90 })));
        var second = await Open(w.Admin, new { typeId = withApproval, customerId = customer, assetId = phone, report = "Conector falhando de novo" });
        second.GetProperty("warrantyAlert").GetProperty("number").GetInt64().ShouldBe(first.GetProperty("number").GetInt64());

        // Cancelar OS aprovada devolve a reserva da peça.
        var part = await Part(w.Admin, "Conector USB-C", 30m, stock: 1m);
        await AddItem(w.Admin, Id(second), part);
        await Ok(await w.Admin.PostAsync($"{S}/{Id(second)}/quote", null));
        var items = (await Ok(await w.Admin.GetAsync($"{S}/{Id(second)}"))).GetProperty("items").EnumerateArray().Select(Id).ToArray();
        await Ok(await w.Admin.PostAsJsonAsync($"{S}/{Id(second)}/decision", new { approvedItemIds = items, approvedBy = "Léo" }));
        (await Ok(await w.Admin.GetAsync($"/api/v1/inventory/stock?itemId={part}"))).GetProperty("items")[0].GetProperty("available").GetDecimal().ShouldBe(0m);
        var canceled = await Ok(await w.Admin.PostAsJsonAsync($"{S}/{Id(second)}/cancel", new { reason = "Cliente desistiu" }));
        canceled.GetProperty("status").GetString().ShouldBe("Canceled");
        (await Ok(await w.Admin.GetAsync($"/api/v1/inventory/stock?itemId={part}"))).GetProperty("items")[0].GetProperty("available").GetDecimal().ShouldBe(1m);
    }

    [Fact]
    public async Task Atendente_opera_a_os_e_sem_permissao_nao_ve()
    {
        var w = await WorldAsync();
        var attendant = fixture.Factory.ClientFor(w.Tenant, "serviceorders.orders.read", "serviceorders.orders.write");
        var os = await Open(attendant, new { customerName = "Bia Cliente", customerPhone = "11933332222", report = "Impressora atolando" });
        (await attendant.PostAsJsonAsync($"{S}/types", new { name = "X", requiresApproval = true, defaultDueDays = 1, warrantyDays = 1 })).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await fixture.Factory.ClientFor(w.Tenant, "catalog.items.read").GetAsync($"{S}/{Id(os)}")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await Ok(await attendant.GetAsync($"{S}/types"))).EnumerateArray().Single().GetProperty("name").GetString().ShouldBe("Manutenção corretiva");
    }
}
