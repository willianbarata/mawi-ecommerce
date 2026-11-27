using System.Net;
using System.Net.Http.Json;
using Orbe.Api.IntegrationTests.Infrastructure;

namespace Orbe.Api.IntegrationTests.Modules;

[Collection(ApiCollection.Name)]
public sealed class PaymentsEndpointTests(ApiFixture fixture)
{
    private sealed record Charge(Guid Id, Guid OrderId, decimal Amount, string Status, bool CanSimulate, string? PixCode);

    private sealed record Payment(string Method, decimal Amount, string? Reference);

    private sealed record Order(Guid Id, string PaymentStatus, decimal Balance, List<Payment> Payments);

    private HttpClient Owner(Guid tenant) => fixture.Factory.ClientFor(tenant, "*");

    private static async Task<Order> PlacedOrder(HttpClient c, decimal price, int quantity)
    {
        var item = await c.PostAsJsonAsync("/api/v1/catalog/items", new { type = "Product", name = "Pizza", sku = $"P{Guid.NewGuid():N}"[..12], price, unit = "UN", trackStock = false });
        item.EnsureSuccessStatusCode();
        var r = await c.PostAsJsonAsync("/api/v1/sales/orders", new { channel = "Phone", serviceType = "Takeout", lines = new[] { new { itemId = await item.Content.ReadFromJsonAsync<Guid>(), quantity } }, place = true });
        r.StatusCode.ShouldBe(HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<Order>())!;
    }

    private static async Task<T> Ok<T>(HttpResponseMessage r)
    {
        r.StatusCode.ShouldBe(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<T>())!;
    }

    [Fact]
    public async Task CA_PAY_01_02_pix_pago_marca_o_pedido_e_confirmacao_repetida_nao_duplica()
    {
        var c = Owner(Guid.CreateVersion7());
        var order = await PlacedOrder(c, 50m, 2);

        var charge = await Ok<Charge>(await c.PostAsJsonAsync("/api/v1/payments/charges/pix", new { orderId = order.Id }));
        charge.Amount.ShouldBe(100m);
        charge.Status.ShouldBe("Pending");
        charge.CanSimulate.ShouldBeTrue();
        charge.PixCode.ShouldNotBeNull().ShouldStartWith("000201");

        // Gerar de novo reaproveita a mesma cobrança pendente (um QR por pedido).
        (await Ok<Charge>(await c.PostAsJsonAsync("/api/v1/payments/charges/pix", new { orderId = order.Id }))).Id.ShouldBe(charge.Id);

        // Webhook (aqui simulado) chega 3 vezes.
        for (var i = 0; i < 3; i++)
        {
            (await Ok<Charge>(await c.PostAsync($"/api/v1/payments/charges/{charge.Id}/simulate-paid", null))).Status.ShouldBe("Paid");
        }

        var paid = (await c.GetFromJsonAsync<Order>($"/api/v1/sales/orders/{order.Id}"))!;
        paid.PaymentStatus.ShouldBe("Paid");
        paid.Payments.ShouldHaveSingleItem().Method.ShouldBe("Pix");
        paid.Balance.ShouldBe(0m);

        // Nada mais a cobrar.
        (await c.PostAsJsonAsync("/api/v1/payments/charges/pix", new { orderId = order.Id })).StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Pix_cobra_so_o_que_falta_depois_de_um_pagamento_parcial()
    {
        var c = Owner(Guid.CreateVersion7());
        var order = await PlacedOrder(c, 30m, 3);
        (await c.PostAsJsonAsync($"/api/v1/sales/orders/{order.Id}/payments", new { method = "Cash", amount = 40m })).EnsureSuccessStatusCode();

        var charge = await Ok<Charge>(await c.PostAsJsonAsync("/api/v1/payments/charges/pix", new { orderId = order.Id }));
        charge.Amount.ShouldBe(50m);
        charge.PixCode!.ShouldContain("540550.00");
    }

    [Fact]
    public async Task RN_PAY_01_02_webhook_verificado_e_idempotente_via_inbox()
    {
        var c = Owner(Guid.CreateVersion7());
        var order = await PlacedOrder(c, 75m, 1);
        var charge = await Ok<Charge>(await c.PostAsJsonAsync("/api/v1/payments/charges/pix", new { orderId = order.Id }));

        var eventId = $"evt_{Guid.NewGuid():N}";
        var payload = new
        {
            eventId,
            eventType = "charge.paid",
            chargeId = charge.Id,
            signature = "sim_sig"
        };

        // 1º envio do webhook
        var resp1 = await c.PostAsJsonAsync("/api/v1/payments/webhooks/simulated", payload);
        resp1.StatusCode.ShouldBe(HttpStatusCode.OK);
        var res1 = await resp1.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
        res1.GetProperty("alreadyProcessed").GetBoolean().ShouldBeFalse();

        // Pedido deve estar pago
        var paidOrder = (await c.GetFromJsonAsync<Order>($"/api/v1/sales/orders/{order.Id}"))!;
        paidOrder.PaymentStatus.ShouldBe("Paid");

        // 2º e 3º envios do mesmo webhook (repetido) devem ser identificados como já processados (RN-PAY-02)
        var resp2 = await c.PostAsJsonAsync("/api/v1/payments/webhooks/simulated", payload);
        resp2.StatusCode.ShouldBe(HttpStatusCode.OK);
        var res2 = await resp2.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
        res2.GetProperty("alreadyProcessed").GetBoolean().ShouldBeTrue();

        var resp3 = await c.PostAsJsonAsync("/api/v1/payments/webhooks/simulated", payload);
        resp3.StatusCode.ShouldBe(HttpStatusCode.OK);
        var res3 = await resp3.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
        res3.GetProperty("alreadyProcessed").GetBoolean().ShouldBeTrue();
    }

    [Fact]
    public async Task F3_BE_08_link_de_pagamento_criacao_e_consulta_publica_por_slug()
    {
        var c = Owner(Guid.CreateVersion7());
        var order = await PlacedOrder(c, 120m, 1);

        // Criação do link
        var linkResp = await c.PostAsJsonAsync("/api/v1/payments/links", new
        {
            orderId = order.Id,
            title = "Cobrança WhatsApp",
            description = "Pague seu pedido com comodidade",
            validityMinutes = 60
        });
        linkResp.StatusCode.ShouldBe(HttpStatusCode.OK);
        var link = await linkResp.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
        var slug = link.GetProperty("slug").GetString()!;
        link.GetProperty("amount").GetDecimal().ShouldBe(120m);
        link.GetProperty("status").GetString().ShouldBe("Active");

        // Consulta pública anônima pelo slug
        var anon = fixture.Factory.CreateClient();
        var publicResp = await anon.GetAsync($"/api/v1/payments/links/by-slug/{slug}");
        publicResp.StatusCode.ShouldBe(HttpStatusCode.OK);
        var publicLink = await publicResp.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
        publicLink.GetProperty("slug").GetString().ShouldBe(slug);
        publicLink.GetProperty("title").GetString().ShouldBe("Cobrança WhatsApp");
    }

    [Fact]
    public async Task RN_PAY_03_reconciliacao_de_cobrancas()
    {
        var c = Owner(Guid.CreateVersion7());
        var order = await PlacedOrder(c, 40m, 1);
        await c.PostAsJsonAsync("/api/v1/payments/charges/pix", new { orderId = order.Id });

        var r = await c.PostAsync("/api/v1/payments/charges/reconcile", null);
        r.StatusCode.ShouldBe(HttpStatusCode.OK);
        var res = await r.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
        res.TryGetProperty("checkedCount", out _).ShouldBeTrue();
    }
}
