using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Mawi.Api.IntegrationTests.Infrastructure;
using Shouldly;
using Xunit;

namespace Mawi.Api.IntegrationTests.Modules;

/// <summary>Salão, comandas, cozinha e QR da mesa (F8).</summary>
[Collection(ApiCollection.Name)]
public sealed class DiningEndpointTests(ApiFixture fixture)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static async Task<JsonElement> Ok(HttpResponseMessage r)
    {
        var body = await r.Content.ReadAsStringAsync();
        r.IsSuccessStatusCode.ShouldBeTrue(body);
        return string.IsNullOrEmpty(body) ? default : JsonSerializer.Deserialize<JsonElement>(body, Json);
    }

    private sealed record Hall(FoodWorld Food, Guid Table12, Guid Table13, Guid Prato, Guid Refri, Guid Cozinha, Guid Bar, Guid Terminal);

    private async Task<Hall> HallAsync()
    {
        var w = await FoodSetup.CreateAsync(fixture.Factory, "salao");
        var a = w.Admin;
        Guid Id(JsonElement e) => e.ValueKind == JsonValueKind.String ? e.GetGuid() : e.GetProperty("id").GetGuid();

        var pratos = Id(await Ok(await a.PostAsJsonAsync("/api/v1/catalog/categories", new { name = "Pratos", order = 1 })));
        var bebidas = Id(await Ok(await a.PostAsJsonAsync("/api/v1/catalog/categories", new { name = "Bebidas", order = 2 })));
        var prato = await (await a.PostAsJsonAsync("/api/v1/catalog/items", new { name = "Prato executivo", type = "Product", unit = "UN", price = 60m, trackStock = false, categoryId = pratos, channels = new[] { "menu" } })).Content.ReadFromJsonAsync<Guid>();
        var refri = await (await a.PostAsJsonAsync("/api/v1/catalog/items", new { name = "Refrigerante lata", type = "Product", unit = "UN", price = 6m, trackStock = false, categoryId = bebidas, channels = new[] { "menu" } })).Content.ReadFromJsonAsync<Guid>();

        var area = Id(await Ok(await a.PostAsJsonAsync("/api/v1/foodservice/areas", new { name = "Salão", order = 0 })));
        var t12 = Id(await Ok(await a.PostAsJsonAsync("/api/v1/foodservice/tables", new { areaId = area, number = "12", seats = 4 })));
        var t13 = Id(await Ok(await a.PostAsJsonAsync("/api/v1/foodservice/tables", new { areaId = area, number = "13", seats = 2 })));

        // Bar imprime no caixa do balcão; a cozinha é a praça padrão (só KDS).
        var terminal = Id(await Ok(await a.PostAsJsonAsync("/api/v1/pos/terminals", new { name = "Caixa do bar" })));
        var cozinha = Id(await Ok(await a.PostAsJsonAsync("/api/v1/foodservice/stations", new { name = "Cozinha", isDefault = true, showOnKds = true })));
        var bar = Id(await Ok(await a.PostAsJsonAsync("/api/v1/foodservice/stations", new { name = "Bar", isDefault = false, showOnKds = true, printTerminalId = terminal, categoryIds = new[] { bebidas } })));
        (await Ok(await a.PutAsJsonAsync("/api/v1/foodservice/dining/settings", new { serviceFeePercent = 10m, couvertPerPerson = 0m, approveQrOrders = false, kdsWarnMinutes = 10, kdsLateMinutes = 20 }))).GetProperty("serviceFeePercent").GetDecimal().ShouldBe(10m);
        return new Hall(w, t12, t13, prato, refri, cozinha, bar, terminal);
    }

    private static object Item(Guid itemId, decimal quantity, Guid? clientId = null, string? notes = null) =>
        new { clientId = clientId ?? Guid.NewGuid(), itemId, variantId = (Guid?)null, quantity, notes, modifiers = Array.Empty<object>() };

    private static async Task<JsonElement> Open(HttpClient c, Guid table, int people = 3) =>
        await Ok(await c.PostAsJsonAsync("/api/v1/foodservice/tabs", new { tableId = table, people }));

    [Fact]
    public async Task CA_FOOD_04_mesa_de_180_dividida_por_3_com_10_porcento_da_3_partes_de_66_e_fecha_no_canal_mesa()
    {
        var h = await HallAsync();
        var a = h.Food.Admin;
        var tab = await Open(a, h.Table12);
        var id = tab.GetProperty("id").GetGuid();
        tab.GetProperty("label").GetString().ShouldBe("Mesa 12");

        await Ok(await a.PostAsJsonAsync($"/api/v1/foodservice/tabs/{id}/items", new { items = new[] { Item(h.Prato, 3) }, send = true }));
        var bill = (await Ok(await a.GetAsync($"/api/v1/foodservice/tabs/{id}?parts=3"))).GetProperty("bill");
        bill.GetProperty("items").GetDecimal().ShouldBe(180m);
        bill.GetProperty("serviceFee").GetDecimal().ShouldBe(18m);
        bill.GetProperty("total").GetDecimal().ShouldBe(198m);
        bill.GetProperty("parts").EnumerateArray().Select(p => p.GetDecimal()).ShouldBe([66m, 66m, 66m]);

        // Fechar com saldo em aberto é recusado (RN-FOOD-06).
        (await a.PostAsync($"/api/v1/foodservice/tabs/{id}/close", null)).StatusCode.ShouldBe(HttpStatusCode.Conflict);

        await Ok(await a.PostAsJsonAsync($"/api/v1/foodservice/tabs/{id}/payments", new { method = "Pix", amount = 66m }));
        var paid2 = await Ok(await a.PostAsJsonAsync($"/api/v1/foodservice/tabs/{id}/payments", new { method = "Cash", amount = 66m, received = 70m }));
        paid2.GetProperty("bill").GetProperty("balance").GetDecimal().ShouldBe(66m);
        var map = await Ok(await a.GetAsync("/api/v1/foodservice/tables"));
        map.EnumerateArray().Single(t => t.GetProperty("id").GetGuid() == h.Table12).GetProperty("status").GetString().ShouldBe("Occupied");

        // Pagamento acima do saldo é recusado.
        (await a.PostAsJsonAsync($"/api/v1/foodservice/tabs/{id}/payments", new { method = "CreditCard", amount = 70m })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        await Ok(await a.PostAsJsonAsync($"/api/v1/foodservice/tabs/{id}/payments", new { method = "CreditCard", amount = 66m, reference = "VISA 1234" }));

        var closed = await Ok(await a.PostAsync($"/api/v1/foodservice/tabs/{id}/close", null));
        closed.GetProperty("status").GetString().ShouldBe("Closed");
        var order = await Ok(await a.GetAsync($"/api/v1/sales/orders/{closed.GetProperty("orderId").GetGuid()}"));
        order.GetProperty("channel").GetString().ShouldBe("Table");
        order.GetProperty("total").GetDecimal().ShouldBe(198m);
        order.GetProperty("status").GetString().ShouldBe("Completed");
        order.GetProperty("payments").GetArrayLength().ShouldBe(3);

        map = await Ok(await a.GetAsync("/api/v1/foodservice/tables"));
        map.EnumerateArray().Single(t => t.GetProperty("id").GetGuid() == h.Table12).GetProperty("status").GetString().ShouldBe("Free");
    }

    [Fact]
    public async Task CA_FOOD_04_taxa_de_servico_recusada_pelo_cliente_sai_da_conta()
    {
        var h = await HallAsync();
        var a = h.Food.Admin;
        var id = (await Open(a, h.Table12)).GetProperty("id").GetGuid();
        await Ok(await a.PostAsJsonAsync($"/api/v1/foodservice/tabs/{id}/items", new { items = new[] { Item(h.Prato, 1) }, send = true }));
        var tab = await Ok(await a.PutAsJsonAsync($"/api/v1/foodservice/tabs/{id}", new { people = 2, serviceFeeRemoved = true }));
        tab.GetProperty("bill").GetProperty("serviceFee").GetDecimal().ShouldBe(0m);
        tab.GetProperty("bill").GetProperty("total").GetDecimal().ShouldBe(60m);
    }

    [Fact]
    public async Task CA_FOOD_05_garcom_reenvia_o_que_lancou_sem_internet_e_nada_duplica()
    {
        var h = await HallAsync();
        var a = h.Food.Admin;
        var id = (await Open(a, h.Table12)).GetProperty("id").GetGuid();
        var batch = new[] { Item(h.Prato, 1, Guid.NewGuid(), "sem cebola"), Item(h.Refri, 2, Guid.NewGuid()) };

        await Ok(await a.PostAsJsonAsync($"/api/v1/foodservice/tabs/{id}/items", new { items = batch, send = true }));
        var again = await Ok(await a.PostAsJsonAsync($"/api/v1/foodservice/tabs/{id}/items", new { items = batch, send = true }));

        again.GetProperty("items").GetArrayLength().ShouldBe(2);
        var tickets = await Ok(await a.GetAsync("/api/v1/foodservice/kds/tickets"));
        tickets.EnumerateArray().Count(t => t.GetProperty("label").GetString() == "Mesa 12").ShouldBe(2); // cozinha + bar, uma vez só
    }

    [Fact]
    public async Task F8_BE_05_itens_vao_para_a_praca_certa_o_bar_imprime_e_o_kds_avanca()
    {
        var h = await HallAsync();
        var a = h.Food.Admin;
        var id = (await Open(a, h.Table12)).GetProperty("id").GetGuid();
        await Ok(await a.PostAsJsonAsync($"/api/v1/foodservice/tabs/{id}/items", new { items = new[] { Item(h.Prato, 2, notes: "bem passado"), Item(h.Refri, 3) }, send = false }));
        (await Ok(await a.GetAsync("/api/v1/foodservice/kds/tickets"))).GetArrayLength().ShouldBe(0); // só lançado, não enviado
        await Ok(await a.PostAsync($"/api/v1/foodservice/tabs/{id}/send", null));

        var kitchen = (await Ok(await a.GetAsync($"/api/v1/foodservice/kds/tickets?stationId={h.Cozinha}"))).EnumerateArray().ShouldHaveSingleItem();
        kitchen.GetProperty("items").EnumerateArray().ShouldHaveSingleItem().GetProperty("name").GetString().ShouldBe("Prato executivo");
        kitchen.GetProperty("items")[0].GetProperty("notes").GetString().ShouldBe("bem passado");
        var bar = (await Ok(await a.GetAsync($"/api/v1/foodservice/kds/tickets?stationId={h.Bar}"))).EnumerateArray().ShouldHaveSingleItem();
        bar.GetProperty("items")[0].GetProperty("quantity").GetDecimal().ShouldBe(3m);

        // Comanda do bar na fila de impressão do caixa (sem preços).
        var jobs = await Ok(await a.GetAsync($"/api/v1/pos/terminals/{h.Terminal}/print-jobs"));
        var slip = jobs.EnumerateArray().Single(j => j.GetProperty("kind").GetString() == "Kitchen");
        slip.GetProperty("lines").ToString().ShouldContain("Refrigerante lata");
        slip.GetProperty("lines").ToString().ShouldNotContain("R$");

        var ticket = kitchen.GetProperty("id").GetGuid();
        (await Ok(await a.PostAsJsonAsync($"/api/v1/foodservice/kds/tickets/{ticket}/status", new { status = "Preparing" }))).GetProperty("status").GetString().ShouldBe("Preparing");
        (await Ok(await a.PostAsJsonAsync($"/api/v1/foodservice/kds/tickets/{ticket}/status", new { status = "Ready" }))).GetProperty("readyAt").ValueKind.ShouldNotBe(JsonValueKind.Null);
        (await a.PostAsJsonAsync($"/api/v1/foodservice/kds/tickets/{ticket}/status", new { status = "New" })).StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task RN_FOOD_05_item_enviado_so_cancela_com_permissao_e_motivo_e_a_praca_ve_o_cancelamento()
    {
        var h = await HallAsync();
        var a = h.Food.Admin;
        var id = (await Open(a, h.Table12)).GetProperty("id").GetGuid();
        var tab = await Ok(await a.PostAsJsonAsync($"/api/v1/foodservice/tabs/{id}/items", new { items = new[] { Item(h.Prato, 1), Item(h.Refri, 1) }, send = true }));
        var sentPrato = tab.GetProperty("items").EnumerateArray().Single(i => i.GetProperty("name").GetString() == "Prato executivo").GetProperty("id").GetGuid();

        var waiter = fixture.Factory.ClientFor(h.Food.TenantId, "foodservice.tables.read", "foodservice.tabs.read", "foodservice.tabs.write");
        (await waiter.PostAsJsonAsync($"/api/v1/foodservice/tabs/{id}/items/{sentPrato}/cancel", new { reason = "Cliente desistiu" })).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await a.PostAsJsonAsync($"/api/v1/foodservice/tabs/{id}/items/{sentPrato}/cancel", new { reason = "" })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var canceled = await Ok(await a.PostAsJsonAsync($"/api/v1/foodservice/tabs/{id}/items/{sentPrato}/cancel", new { reason = "Cliente desistiu" }));
        canceled.GetProperty("bill").GetProperty("items").GetDecimal().ShouldBe(6m);

        var kitchen = await Ok(await a.GetAsync($"/api/v1/foodservice/kds/tickets?stationId={h.Cozinha}&includeDone=true"));
        kitchen.EnumerateArray().ShouldHaveSingleItem().GetProperty("status").GetString().ShouldBe("Canceled");

        // Item ainda não enviado sai sem motivo, até pelo garçom.
        var pending = await Ok(await waiter.PostAsJsonAsync($"/api/v1/foodservice/tabs/{id}/items", new { items = new[] { Item(h.Refri, 1) }, send = false }));
        var pendingId = pending.GetProperty("items").EnumerateArray().Single(i => i.GetProperty("status").GetString() == "Pending").GetProperty("id").GetGuid();
        await Ok(await waiter.PostAsJsonAsync($"/api/v1/foodservice/tabs/{id}/items/{pendingId}/cancel", new { reason = (string?)null }));
    }

    [Fact]
    public async Task F8_BE_02_transferir_itens_e_juntar_mesas_levam_itens_e_pagamentos()
    {
        var h = await HallAsync();
        var a = h.Food.Admin;
        var t12 = await Open(a, h.Table12, 2);
        var id12 = t12.GetProperty("id").GetGuid();
        var tab = await Ok(await a.PostAsJsonAsync($"/api/v1/foodservice/tabs/{id12}/items", new { items = new[] { Item(h.Prato, 1), Item(h.Refri, 2) }, send = true }));
        var refriLine = tab.GetProperty("items").EnumerateArray().Single(i => i.GetProperty("name").GetString() == "Refrigerante lata").GetProperty("id").GetGuid();

        // Refrigerante vai para a mesa 13 (que ganha conta).
        var t13 = await Ok(await a.PostAsJsonAsync($"/api/v1/foodservice/tabs/{id12}/transfer", new { tableId = h.Table13, itemIds = new[] { refriLine } }));
        t13.GetProperty("label").GetString().ShouldBe("Mesa 13");
        t13.GetProperty("bill").GetProperty("items").GetDecimal().ShouldBe(12m);
        var id13 = t13.GetProperty("id").GetGuid();
        await Ok(await a.PostAsJsonAsync($"/api/v1/foodservice/tabs/{id13}/payments", new { method = "Pix", amount = 5m }));

        // Junta a 13 na 12: itens e pagamento vêm juntos.
        var merged = await Ok(await a.PostAsJsonAsync($"/api/v1/foodservice/tabs/{id12}/merge", new { otherTabId = id13 }));
        merged.GetProperty("bill").GetProperty("items").GetDecimal().ShouldBe(72m);
        merged.GetProperty("bill").GetProperty("paid").GetDecimal().ShouldBe(5m);
        merged.GetProperty("people").GetInt32().ShouldBe(3);
        (await Ok(await a.GetAsync("/api/v1/foodservice/tables"))).EnumerateArray().Single(t => t.GetProperty("id").GetGuid() == h.Table13).GetProperty("status").GetString().ShouldBe("Free");
    }

    [Fact]
    public async Task F8_BE_04_cliente_pede_pelo_qr_da_mesa_chama_o_garcom_e_pede_a_conta()
    {
        var h = await HallAsync();
        var a = h.Food.Admin;
        await Ok(await a.PutAsJsonAsync("/api/v1/foodservice/dining/settings", new { serviceFeePercent = 10m, couvertPerPerson = 0m, approveQrOrders = true, kdsWarnMinutes = 10, kdsLateMinutes = 20 }));
        var token = (await Ok(await a.GetAsync("/api/v1/foodservice/tables"))).EnumerateArray().Single(t => t.GetProperty("id").GetGuid() == h.Table12).GetProperty("qrToken").GetString();

        var pub = FoodSetup.Public(fixture.Factory, h.Food.Host);
        (await Ok(await pub.GetAsync($"/api/v1/public/tables/{token}"))).GetProperty("number").GetString().ShouldBe("12");
        var placed = await Ok(await pub.PostAsJsonAsync($"/api/v1/public/tables/{token}/orders", new { items = new[] { Item(h.Refri, 2) } }));
        placed.GetProperty("items").EnumerateArray().ShouldHaveSingleItem().GetProperty("status").GetString().ShouldBe("AwaitingApproval");
        placed.GetProperty("approvalRequired").GetBoolean().ShouldBeTrue();
        (await Ok(await a.GetAsync("/api/v1/foodservice/kds/tickets"))).GetArrayLength().ShouldBe(0);

        // Garçom aprova → vai para o bar.
        var map = await Ok(await a.GetAsync("/api/v1/foodservice/tables"));
        var table = map.EnumerateArray().Single(t => t.GetProperty("id").GetGuid() == h.Table12);
        table.GetProperty("awaitingApproval").GetInt32().ShouldBe(1);
        await Ok(await a.PostAsync($"/api/v1/foodservice/tabs/{table.GetProperty("tabId").GetGuid()}/approve", null));
        (await Ok(await a.GetAsync($"/api/v1/foodservice/kds/tickets?stationId={h.Bar}"))).GetArrayLength().ShouldBe(1);

        (await Ok(await pub.PostAsync($"/api/v1/public/tables/{token}/call-waiter", null))).GetProperty("waiterCalled").GetBoolean().ShouldBeTrue();
        (await Ok(await pub.PostAsync($"/api/v1/public/tables/{token}/request-bill", null))).GetProperty("billRequested").GetBoolean().ShouldBeTrue();
        (await Ok(await a.GetAsync("/api/v1/foodservice/tables"))).EnumerateArray().Single(t => t.GetProperty("id").GetGuid() == h.Table12).GetProperty("status").GetString().ShouldBe("BillRequested");

        // Conta paga e fechada: a mesa fica livre e o chamado de garçom não sobra para o próximo cliente.
        var tabId = table.GetProperty("tabId").GetGuid();
        var balance = (await Ok(await a.GetAsync($"/api/v1/foodservice/tabs/{tabId}"))).GetProperty("bill").GetProperty("balance").GetDecimal();
        await Ok(await a.PostAsJsonAsync($"/api/v1/foodservice/tabs/{tabId}/payments", new { method = "Pix", amount = balance, received = (decimal?)null, reference = (string?)null }));
        await Ok(await a.PostAsync($"/api/v1/foodservice/tabs/{tabId}/close", null));
        var freed = (await Ok(await a.GetAsync("/api/v1/foodservice/tables"))).EnumerateArray().Single(t => t.GetProperty("id").GetGuid() == h.Table12);
        freed.GetProperty("status").GetString().ShouldBe("Free");
        (await Ok(await pub.GetAsync($"/api/v1/public/tables/{token}"))).GetProperty("waiterCalled").GetBoolean().ShouldBeFalse();

        // QR inventado ou de outra empresa não abre nada.
        (await pub.GetAsync($"/api/v1/public/tables/{new string('a', 32)}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var other = await FoodSetup.CreateAsync(fixture.Factory, "outra");
        (await FoodSetup.Public(fixture.Factory, other.Host).GetAsync($"/api/v1/public/tables/{token}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }
}
