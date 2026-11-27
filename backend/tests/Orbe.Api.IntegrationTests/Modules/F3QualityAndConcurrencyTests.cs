using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Orbe.Api.IntegrationTests.Infrastructure;

namespace Orbe.Api.IntegrationTests.Modules;

[Collection(ApiCollection.Name)]
public sealed class F3QualityAndConcurrencyTests(ApiFixture fixture)
{
    private HttpClient Owner(Guid tenant) => fixture.Factory.ClientFor(tenant, "*");

    private sealed record OrderDto(
        Guid Id,
        int? Number,
        decimal Subtotal,
        decimal DiscountAmount,
        decimal Total,
        decimal Balance,
        decimal Paid,
        string Status,
        string PaymentStatus);

    private static async Task<Guid> CreateProduct(HttpClient c, string name, decimal price)
    {
        var res = await c.PostAsJsonAsync("/api/v1/catalog/items", new
        {
            type = "Product",
            name,
            sku = $"SKU-{Guid.NewGuid():N}"[..12],
            price,
            unit = "UN",
            trackStock = false
        });
        res.EnsureSuccessStatusCode();
        return await res.Content.ReadFromJsonAsync<Guid>();
    }

    [Fact]
    public async Task F3_QA_01_CA_SAL_01_pedido_desconto_e_entrega()
    {
        var tenant = Guid.CreateVersion7();
        var c = Owner(tenant);

        var itemId = await CreateProduct(c, "Produto R$ 100", 100m);

        // Pedido de R$ 100 com desconto de 10% (R$ 10) e taxa de entrega R$ 8 -> Total R$ 98,00
        var orderResp = await c.PostAsJsonAsync("/api/v1/sales/orders", new
        {
            channel = "Phone",
            serviceType = "Delivery",
            customerName = "Maria",
            customerPhone = "11999990000",
            lines = new[] { new { itemId, quantity = 1 } },
            fees = new[] { new { kind = "Delivery", amount = 8m } },
            discountAmount = 10m,
            discountReason = "Desconto promocional 10%",
            delivery = new { zipCode = "01001-000", street = "Praça da Sé", number = "1", district = "Sé", city = "São Paulo", state = "SP" },
            place = true
        });

        orderResp.StatusCode.ShouldBe(HttpStatusCode.Created, await orderResp.Content.ReadAsStringAsync());
        var order = (await orderResp.Content.ReadFromJsonAsync<OrderDto>())!;

        order.Subtotal.ShouldBe(100m);
        order.DiscountAmount.ShouldBe(10m);
        order.Total.ShouldBe(98m);
        order.Balance.ShouldBe(98m);
    }

    [Fact]
    public async Task F3_QA_02_concorrencia_webhooks_duplicados_simultaneos_nao_duplicam_pagamento()
    {
        var tenant = Guid.CreateVersion7();
        var c = Owner(tenant);

        var itemId = await CreateProduct(c, "Produto Concorrência", 150m);
        var orderResp = await c.PostAsJsonAsync("/api/v1/sales/orders", new
        {
            channel = "Phone",
            serviceType = "Takeout",
            lines = new[] { new { itemId, quantity = 1 } },
            place = true
        });
        orderResp.StatusCode.ShouldBe(HttpStatusCode.Created, await orderResp.Content.ReadAsStringAsync());
        var order = (await orderResp.Content.ReadFromJsonAsync<OrderDto>())!;

        // Gera cobrança Pix
        var chargeResp = await c.PostAsJsonAsync("/api/v1/payments/charges/pix", new { orderId = order.Id });
        chargeResp.StatusCode.ShouldBe(HttpStatusCode.OK);
        var charge = await chargeResp.Content.ReadFromJsonAsync<JsonElement>();
        var chargeId = charge.GetProperty("id").GetGuid();

        var sharedEventId = $"evt_conc_{Guid.NewGuid():N}";
        var payload = new
        {
            eventId = sharedEventId,
            eventType = "charge.paid",
            chargeId,
            signature = "sim_sig"
        };

        // Dispara 5 webhooks exatamente simultâneos com o mesmo eventId
        var tasks = Enumerable.Range(0, 5).Select(_ => c.PostAsJsonAsync("/api/v1/payments/webhooks/simulated", payload));
        var responses = await Task.WhenAll(tasks);

        // Todos devem responder 200 OK
        foreach (var r in responses)
        {
            r.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        // Exatamente 1 deve ser alreadyProcessed = false, e os demais 4 devem ser alreadyProcessed = true
        var bodies = await Task.WhenAll(responses.Select(r => r.Content.ReadFromJsonAsync<JsonElement>()));
        bodies.Count(b => !b.GetProperty("alreadyProcessed").GetBoolean()).ShouldBe(1);
        bodies.Count(b => b.GetProperty("alreadyProcessed").GetBoolean()).ShouldBe(4);

        // O pedido deve estar pago com exatamente R$ 150 pagos e saldo 0
        var paidOrder = (await c.GetFromJsonAsync<OrderDto>($"/api/v1/sales/orders/{order.Id}"))!;
        paidOrder.PaymentStatus.ShouldBe("Paid");
        paidOrder.Paid.ShouldBe(150m);
        paidOrder.Balance.ShouldBe(0m);
    }

    [Fact]
    public async Task F3_QA_02_concorrencia_dois_pagamentos_simultaneos_pelo_saldo_total()
    {
        var tenant = Guid.CreateVersion7();
        var c = Owner(tenant);

        var itemId = await CreateProduct(c, "Produto Pagamento Concorrente", 200m);
        var orderResp = await c.PostAsJsonAsync("/api/v1/sales/orders", new
        {
            channel = "Pos",
            serviceType = "Counter",
            lines = new[] { new { itemId, quantity = 1 } },
            place = true
        });
        orderResp.StatusCode.ShouldBe(HttpStatusCode.Created, await orderResp.Content.ReadAsStringAsync());
        var order = (await orderResp.Content.ReadFromJsonAsync<OrderDto>())!;

        // Dois caixas tentam registrar pagamento simultâneo de R$ 200
        var pay1 = c.PostAsJsonAsync($"/api/v1/sales/orders/{order.Id}/payments", new { method = "Cash", amount = 200m });
        var pay2 = c.PostAsJsonAsync($"/api/v1/sales/orders/{order.Id}/payments", new { method = "Cash", amount = 200m });

        var responses = await Task.WhenAll(pay1, pay2);

        // Pelo menos um deve ser bem-sucedido
        responses.Any(r => r.IsSuccessStatusCode).ShouldBeTrue();

        var updatedOrder = (await c.GetFromJsonAsync<OrderDto>($"/api/v1/sales/orders/{order.Id}"))!;
        updatedOrder.PaymentStatus.ShouldBe("Paid");
        updatedOrder.Balance.ShouldBe(0m);
    }

    [Fact]
    public async Task F3_QA_03_fluxo_sandbox_psp_cobranca_webhook_e_reconciliacao()
    {
        var tenant = Guid.CreateVersion7();
        var c = Owner(tenant);

        // 1. Cria pedido manual
        var itemId = await CreateProduct(c, "Smartphone Teste PSP", 1200m);
        var orderResp = await c.PostAsJsonAsync("/api/v1/sales/orders", new
        {
            channel = "Whatsapp",
            serviceType = "Takeout",
            lines = new[] { new { itemId, quantity = 1 } },
            place = true
        });
        orderResp.StatusCode.ShouldBe(HttpStatusCode.Created, await orderResp.Content.ReadAsStringAsync());
        var order = (await orderResp.Content.ReadFromJsonAsync<OrderDto>())!;

        // 2. Cobra via Pix no sandbox (gera BR Code Bacen válido)
        var chargeResp = await c.PostAsJsonAsync("/api/v1/payments/charges/pix", new { orderId = order.Id });
        chargeResp.StatusCode.ShouldBe(HttpStatusCode.OK);
        var charge = await chargeResp.Content.ReadFromJsonAsync<JsonElement>();
        var chargeId = charge.GetProperty("id").GetGuid();
        var pixCode = charge.GetProperty("pixCode").GetString()!;
        pixCode.ShouldStartWith("000201");
        charge.GetProperty("status").GetString().ShouldBe("Pending");

        // 3. Webhook de liquidação no sandbox
        var webhookResp = await c.PostAsJsonAsync("/api/v1/payments/webhooks/simulated", new
        {
            eventId = $"evt_sandbox_{Guid.NewGuid():N}",
            eventType = "charge.paid",
            chargeId,
            signature = "sim_sig"
        });
        webhookResp.StatusCode.ShouldBe(HttpStatusCode.OK);

        // 4. Pedido confirmado como pago
        var paidOrder = (await c.GetFromJsonAsync<OrderDto>($"/api/v1/sales/orders/{order.Id}"))!;
        paidOrder.PaymentStatus.ShouldBe("Paid");
        paidOrder.Paid.ShouldBe(1200m);

        // 5. Reconciliação executada sem erro
        var reconcileResp = await c.PostAsync("/api/v1/payments/charges/reconcile", null);
        reconcileResp.StatusCode.ShouldBe(HttpStatusCode.OK);
    }
}
