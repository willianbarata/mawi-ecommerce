using System.Net;
using System.Net.Http.Json;
using Mawi.Api.IntegrationTests.Infrastructure;

namespace Mawi.Api.IntegrationTests.Modules;

[Collection(ApiCollection.Name)]
public sealed class SalesEndpointTests(ApiFixture fixture)
{
    private const string Orders = "/api/v1/sales/orders";

    private sealed record Line(Guid ItemId, string Name, decimal Quantity, decimal UnitPrice, decimal PromotionDiscount, decimal AllocatedDiscount, decimal Total);

    private sealed record Payment(string Method, decimal Amount, decimal Change);

    private sealed record Order(Guid Id, long? Number, string Status, string PaymentStatus, string? CustomerName, decimal Subtotal, decimal DiscountAmount, decimal FeesTotal, decimal Total, decimal Paid, decimal Balance, List<Line> Lines, List<Payment> Payments);

    private sealed record Summary(Guid Id, long? Number, string Status, decimal Total);

    private sealed record Paged(List<Summary> Items, long TotalCount);

    private sealed record Stock(Guid ItemId, decimal OnHand, decimal Reserved, decimal Available);

    private sealed record PagedStock(List<Stock> Items);

    private HttpClient Owner(Guid tenant) => fixture.Factory.ClientFor(tenant, "*");

    private static async Task<Guid> Item(HttpClient c, string name, decimal price, bool trackStock = true)
    {
        var r = await c.PostAsJsonAsync("/api/v1/catalog/items", new { type = "Product", name, sku = $"S{Guid.NewGuid():N}"[..12], price, unit = "UN", trackStock });
        r.StatusCode.ShouldBe(HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
        return await r.Content.ReadFromJsonAsync<Guid>();
    }

    private static async Task<Order> Send(HttpResponseMessage r, HttpStatusCode expected = HttpStatusCode.OK)
    {
        r.StatusCode.ShouldBe(expected, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<Order>())!;
    }

    private static async Task<Stock> StockOf(HttpClient c, Guid item) =>
        (await c.GetFromJsonAsync<PagedStock>($"/api/v1/inventory/stock?itemId={item}"))!.Items.Single();

    [Fact]
    public async Task CA_SAL_01_pedido_por_telefone_com_desconto_e_entrega_totaliza_98()
    {
        var c = Owner(Guid.CreateVersion7());
        var pizza = await Item(c, "Pizza Calabresa", 50m, trackStock: false);

        var order = await Send(await c.PostAsJsonAsync(Orders, new
        {
            channel = "Phone",
            serviceType = "Delivery",
            customerName = "Maria",
            customerPhone = "11999990000",
            lines = new[] { new { itemId = pizza, quantity = 2 } },
            fees = new[] { new { kind = "Delivery", amount = 8m } },
            discountPercent = 10m,
            discountReason = "Cliente fiel",
            delivery = new { zipCode = "01001-000", street = "Praça da Sé", number = "1", district = "Sé", city = "São Paulo", state = "SP" },
        }), HttpStatusCode.Created);

        order.Status.ShouldBe("Draft");
        order.Number.ShouldBeNull();
        order.Subtotal.ShouldBe(100m);
        order.Total.ShouldBe(98m);
        order.Lines.Single().AllocatedDiscount.ShouldBe(10m);
    }

    [Fact]
    public async Task RN_SAL_01_preco_vem_do_catalogo_e_da_promocao_e_fica_congelado()
    {
        var c = Owner(Guid.CreateVersion7());
        var beer = await Item(c, "Cerveja", 10m, trackStock: false);
        (await c.PostAsJsonAsync("/api/v1/catalog/promotions", new { name = "Leve 3 pague 2", kind = "BuyXPayY", buyQuantity = 3, payQuantity = 2, itemIds = new[] { beer }, categoryIds = Array.Empty<Guid>(), channels = Array.Empty<string>(), daysOfWeek = Array.Empty<int>(), isActive = true })).EnsureSuccessStatusCode();

        var order = await Send(await c.PostAsJsonAsync(Orders, new { channel = "Pos", serviceType = "Counter", lines = new[] { new { itemId = beer, quantity = 3 } }, place = true }), HttpStatusCode.Created);
        order.Subtotal.ShouldBe(30m);
        order.Lines.Single().PromotionDiscount.ShouldBe(10m);
        order.Total.ShouldBe(20m);

        // Mudar o preço depois não altera o pedido já feito.
        (await c.PutAsJsonAsync($"/api/v1/catalog/items/{beer}", new { type = "Product", name = "Cerveja", price = 99m, unit = "UN" })).EnsureSuccessStatusCode();
        (await c.GetFromJsonAsync<Order>($"{Orders}/{order.Id}"))!.Lines.Single().UnitPrice.ShouldBe(10m);
    }

    [Fact]
    public async Task RN_SAL_05_numeracao_sem_buracos_mesmo_com_pedidos_simultaneos()
    {
        var c = Owner(Guid.CreateVersion7());
        var item = await Item(c, "Pastel", 8m, trackStock: false);

        var drafts = new List<Guid>();
        for (var i = 0; i < 8; i++)
        {
            drafts.Add((await Send(await c.PostAsJsonAsync(Orders, new { channel = "Pos", serviceType = "Counter", lines = new[] { new { itemId = item, quantity = 1 } } }), HttpStatusCode.Created)).Id);
        }

        // Rascunho não consome número.
        (await c.GetFromJsonAsync<Order>($"{Orders}/{drafts[0]}"))!.Number.ShouldBeNull();

        var placed = await Task.WhenAll(drafts.Select(async id => await Send(await c.PostAsync($"{Orders}/{id}/place", null))));
        placed.Select(o => o.Number!.Value).Order().ShouldBe([1, 2, 3, 4, 5, 6, 7, 8]);

        // Colocar de novo é recusado e não gasta número.
        (await c.PostAsync($"{Orders}/{drafts[0]}/place", null)).StatusCode.ShouldBe(HttpStatusCode.Conflict);
        var next = await Send(await c.PostAsJsonAsync(Orders, new { channel = "Pos", serviceType = "Counter", lines = new[] { new { itemId = item, quantity = 1 } }, place = true }), HttpStatusCode.Created);
        next.Number.ShouldBe(9);
    }

    [Fact]
    public async Task F3_BE_05_estoque_reserva_ao_receber_baixa_ao_concluir_e_libera_ao_cancelar()
    {
        var c = Owner(Guid.CreateVersion7());
        var item = await Item(c, "Refrigerante", 6m);
        (await c.PostAsJsonAsync("/api/v1/inventory/movements", new { itemId = item, kind = "InitialBalance", quantity = 10, unitCost = 3m })).EnsureSuccessStatusCode();

        var order = await Send(await c.PostAsJsonAsync(Orders, new { channel = "Pos", serviceType = "Counter", lines = new[] { new { itemId = item, quantity = 3 } }, place = true }), HttpStatusCode.Created);
        var reserved = await StockOf(c, item);
        reserved.Reserved.ShouldBe(3m);
        reserved.Available.ShouldBe(7m);

        await Send(await c.PostAsJsonAsync($"{Orders}/{order.Id}/payments", new { method = "Cash", amount = 18m, received = 20m }));
        var done = await Send(await c.PostAsJsonAsync($"{Orders}/{order.Id}/status", new { status = "Completed" }));
        done.Status.ShouldBe("Completed");
        done.PaymentStatus.ShouldBe("Paid");
        done.Payments.Single().Change.ShouldBe(2m);
        var after = await StockOf(c, item);
        after.OnHand.ShouldBe(7m);
        after.Reserved.ShouldBe(0m);

        var other = await Send(await c.PostAsJsonAsync(Orders, new { channel = "Phone", serviceType = "Takeout", lines = new[] { new { itemId = item, quantity = 2 } }, place = true }), HttpStatusCode.Created);
        (await StockOf(c, item)).Reserved.ShouldBe(2m);
        await Send(await c.PostAsJsonAsync($"{Orders}/{other.Id}/cancel", new { reason = "Cliente desistiu" }));
        var released = await StockOf(c, item);
        released.Reserved.ShouldBe(0m);
        released.OnHand.ShouldBe(7m);
    }

    [Fact]
    public async Task RN_SAL_02_03_caixa_sem_supervisao_nao_da_desconto_alto_nem_cancela_pedido_pago()
    {
        var tenant = Guid.CreateVersion7();
        var owner = Owner(tenant);
        var item = await Item(owner, "Tênis", 200m, trackStock: false);
        var cashier = fixture.Factory.ClientFor(tenant, "sales.orders.read", "sales.orders.write");

        var high = await cashier.PostAsJsonAsync(Orders, new { channel = "Pos", serviceType = "Counter", lines = new[] { new { itemId = item, quantity = 1 } }, discountPercent = 20m, discountReason = "Amigo" });
        high.StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        var order = await Send(await cashier.PostAsJsonAsync(Orders, new { channel = "Pos", serviceType = "Counter", lines = new[] { new { itemId = item, quantity = 1 } }, discountPercent = 10m, discountReason = "Amigo", place = true }), HttpStatusCode.Created);
        order.Total.ShouldBe(180m);
        await Send(await cashier.PostAsJsonAsync($"{Orders}/{order.Id}/payments", new { method = "Pix", amount = 180m }));

        (await cashier.PostAsJsonAsync($"{Orders}/{order.Id}/cancel", new { reason = "Erro" })).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await Send(await owner.PostAsJsonAsync($"{Orders}/{order.Id}/cancel", new { reason = "Erro" }))).Status.ShouldBe("Canceled");
    }

    [Fact]
    public async Task Lista_filtra_por_status_e_busca_pelo_numero_ou_cliente()
    {
        var c = Owner(Guid.CreateVersion7());
        var item = await Item(c, "Açaí 500ml", 22m, trackStock: false);
        var a = await Send(await c.PostAsJsonAsync(Orders, new { channel = "Whatsapp", serviceType = "Pickup", customerName = "Joana Prado", lines = new[] { new { itemId = item, quantity = 1 } }, place = true }), HttpStatusCode.Created);
        await Send(await c.PostAsJsonAsync(Orders, new { channel = "Pos", serviceType = "Counter", lines = new[] { new { itemId = item, quantity = 2 } } }), HttpStatusCode.Created);

        (await c.GetFromJsonAsync<Paged>($"{Orders}?q=joana"))!.Items.ShouldHaveSingleItem().Id.ShouldBe(a.Id);
        (await c.GetFromJsonAsync<Paged>($"{Orders}?q=%23{a.Number}"))!.Items.ShouldHaveSingleItem().Id.ShouldBe(a.Id);
        (await c.GetFromJsonAsync<Paged>($"{Orders}?status=Draft"))!.TotalCount.ShouldBe(1);
        (await c.GetFromJsonAsync<Paged>(Orders))!.TotalCount.ShouldBe(2);
    }

    private sealed record SalesSummary(decimal SalesToday, int OrdersToday, decimal AverageTicket, decimal SalesYesterday, int OpenOrders, decimal ToReceive);

    [Fact]
    public async Task Resumo_do_painel_soma_vendas_do_dia_ignora_rascunho_e_cancelado()
    {
        var c = Owner(Guid.CreateVersion7());
        var item = await Item(c, "Hambúrguer", 30m, trackStock: false);
        var paid = await Send(await c.PostAsJsonAsync(Orders, new { channel = "Pos", serviceType = "Counter", lines = new[] { new { itemId = item, quantity = 2 } }, place = true }), HttpStatusCode.Created);
        await Send(await c.PostAsJsonAsync($"{Orders}/{paid.Id}/payments", new { method = "Pix", amount = 60m }));
        await Send(await c.PostAsJsonAsync($"{Orders}/{paid.Id}/status", new { status = "Completed" }));
        await Send(await c.PostAsJsonAsync(Orders, new { channel = "Phone", serviceType = "Takeout", lines = new[] { new { itemId = item, quantity = 1 } }, place = true }), HttpStatusCode.Created);
        await Send(await c.PostAsJsonAsync(Orders, new { channel = "Pos", serviceType = "Counter", lines = new[] { new { itemId = item, quantity = 5 } } }), HttpStatusCode.Created); // rascunho
        var canceled = await Send(await c.PostAsJsonAsync(Orders, new { channel = "Pos", serviceType = "Counter", lines = new[] { new { itemId = item, quantity = 3 } }, place = true }), HttpStatusCode.Created);
        await Send(await c.PostAsJsonAsync($"{Orders}/{canceled.Id}/cancel", new { reason = "Teste" }));

        var summary = (await c.GetFromJsonAsync<SalesSummary>("/api/v1/sales/summary"))!;
        summary.SalesToday.ShouldBe(90m);
        summary.OrdersToday.ShouldBe(2);
        summary.AverageTicket.ShouldBe(45m);
        summary.OpenOrders.ShouldBe(1);
        summary.ToReceive.ShouldBe(30m);
    }

    private sealed record CouponOrder(Guid Id, long? Number, string? CouponCode, decimal CouponDiscount, decimal Total);

    [Fact]
    public async Task F3_BE_03_cupom_no_pedido_conta_uso_so_ao_finalizar_e_respeita_o_limite_com_pedidos_simultaneos()
    {
        var c = Owner(Guid.CreateVersion7());
        var item = await Item(c, "Camiseta", 100m, trackStock: false);
        (await c.PostAsJsonAsync("/api/v1/sales/coupons", new { code = "black10", kind = "Percent", value = 10m, maxUses = 2 })).StatusCode.ShouldBe(HttpStatusCode.Created);
        (await c.PostAsJsonAsync("/api/v1/sales/coupons", new { code = "BLACK10", kind = "Amount", value = 5m })).StatusCode.ShouldBe(HttpStatusCode.Conflict);

        var validation = await c.PostAsJsonAsync("/api/v1/sales/coupons/validate", new { code = "black 10", itemsValue = 250m });
        (await validation.Content.ReadAsStringAsync()).ShouldContain("\"discount\":25");

        // Rascunho com cupom não consome uso.
        var draft = await c.PostAsJsonAsync(Orders, new { channel = "Pos", serviceType = "Counter", lines = new[] { new { itemId = item, quantity = 1 } }, couponCode = "BLACK10" });
        var d = (await draft.Content.ReadFromJsonAsync<CouponOrder>())!;
        d.CouponDiscount.ShouldBe(10m);
        d.Total.ShouldBe(90m);

        // 3 rascunhos com o cupom (limite 2) finalizados ao mesmo tempo: exatamente 2 passam.
        var ids = new List<Guid> { d.Id };
        for (var i = 0; i < 2; i++)
        {
            ids.Add((await (await c.PostAsJsonAsync(Orders, new { channel = "Pos", serviceType = "Counter", lines = new[] { new { itemId = item, quantity = 1 } }, couponCode = "BLACK10" })).Content.ReadFromJsonAsync<CouponOrder>())!.Id);
        }

        var results = await Task.WhenAll(ids.Select(id => c.PostAsync($"{Orders}/{id}/place", null)));
        results.Count(r => r.IsSuccessStatusCode).ShouldBe(2);
        var refused = results.Single(r => !r.IsSuccessStatusCode);
        (await refused.Content.ReadAsStringAsync()).ShouldContain("sales.coupon_exhausted");

        var coupons = await c.GetFromJsonAsync<List<System.Text.Json.JsonElement>>("/api/v1/sales/coupons");
        coupons!.Single().GetProperty("uses").GetInt32().ShouldBe(2);
    }

    [Fact]
    public async Task Cupom_invalido_impede_salvar_o_pedido()
    {
        var c = Owner(Guid.CreateVersion7());
        var item = await Item(c, "Boné", 40m, trackStock: false);
        (await c.PostAsJsonAsync("/api/v1/sales/coupons", new { code = "ACIMA100", kind = "Amount", value = 20m, minimumOrder = 100m })).EnsureSuccessStatusCode();

        var r = await c.PostAsJsonAsync(Orders, new { channel = "Pos", serviceType = "Counter", lines = new[] { new { itemId = item, quantity = 1 } }, couponCode = "ACIMA100" });
        (await r.Content.ReadAsStringAsync()).ShouldContain("sales.coupon_minimum");
        (await c.PostAsJsonAsync(Orders, new { channel = "Pos", serviceType = "Counter", lines = new[] { new { itemId = item, quantity = 1 } }, couponCode = "NAOEXISTE" })).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Item_inexistente_ou_de_outro_tenant_nao_entra_no_pedido()
    {
        var other = await Item(Owner(Guid.CreateVersion7()), "Segredo", 1m);
        var r = await Owner(Guid.CreateVersion7()).PostAsJsonAsync(Orders, new { channel = "Pos", serviceType = "Counter", lines = new[] { new { itemId = other, quantity = 1 } } });
        (await r.Content.ReadAsStringAsync()).ShouldContain("sales.item_unavailable");
    }

    [Fact]
    public async Task Devolucao_com_vale_troca_credita_cliente_e_reestorna_estoque()
    {
        var c = Owner(Guid.CreateVersion7());
        var customerRes = await c.PostAsJsonAsync("/api/v1/customers", new { type = "Individual", name = "Carlos Silva", phone = "11988887777" });
        customerRes.EnsureSuccessStatusCode();
        var customerId = await customerRes.Content.ReadFromJsonAsync<Guid>();

        var item = await Item(c, "Tênis Esportivo", 200m, trackStock: true);

        // Entrada de estoque inicial (10 un)
        var entryRes = await c.PostAsJsonAsync("/api/v1/inventory/purchase-entries", new
        {
            invoiceNumber = "100",
            lines = new[] { new { itemId = item, quantity = 10m, unitCost = 100m } }
        });
        entryRes.EnsureSuccessStatusCode();
        var entryId = await entryRes.Content.ReadFromJsonAsync<Guid>();
        (await c.PostAsync($"/api/v1/inventory/purchase-entries/{entryId}/post", null)).EnsureSuccessStatusCode();

        var initialStock = await StockOf(c, item);
        initialStock.OnHand.ShouldBe(10m);

        // Venda de 2 unidades e conclui
        var order = await Send(await c.PostAsJsonAsync(Orders, new
        {
            channel = "Pos",
            serviceType = "Counter",
            customerId,
            lines = new[] { new { itemId = item, quantity = 2 } },
            place = true
        }), HttpStatusCode.Created);

        (await c.PostAsJsonAsync($"{Orders}/{order.Id}/payments", new { method = "Cash", amount = 400m, received = 400m })).EnsureSuccessStatusCode();
        (await c.PostAsJsonAsync($"{Orders}/{order.Id}/status", new { status = "Completed" })).EnsureSuccessStatusCode();

        var stockAfterSale = await StockOf(c, item);
        stockAfterSale.OnHand.ShouldBe(8m);

        // Devolução de 1 unidade com Vale-Troca e Restock
        var orderDetail = (await c.GetFromJsonAsync<Order>($"{Orders}/{order.Id}"))!;
        var retRes = await c.PostAsJsonAsync($"{Orders}/{order.Id}/returns", new
        {
            reason = "Número ficou apertado",
            refundMethod = "StoreCredit",
            lines = new[]
            {
                new { orderLineId = orderDetail.Lines[0].ItemId == item ? (Guid?)null : null, itemId = item, quantity = 1m, destination = "Restock" }
            }
        });
        retRes.StatusCode.ShouldBe(HttpStatusCode.OK, await retRes.Content.ReadAsStringAsync());

        var ret = await retRes.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
        ret.GetProperty("status").GetString().ShouldBe("Completed");
        ret.GetProperty("total").GetDecimal().ShouldBe(200m);

        // Saldo do vale-troca do cliente deve ser R$ 200,00
        var creditRes = await c.GetFromJsonAsync<System.Text.Json.JsonElement>($"/api/v1/sales/customers/{customerId}/store-credit");
        creditRes.GetProperty("balance").GetDecimal().ShouldBe(200m);

        // Estoque reestornado: OnHand volta para 9
        var stockAfterReturn = await StockOf(c, item);
        stockAfterReturn.OnHand.ShouldBe(9m);
    }

    [Fact]
    public async Task CA_SAL_03_troca_de_camisa_M_por_G_gera_devolucao_e_nova_venda_sem_nova_cobranca()
    {
        var c = Owner(Guid.CreateVersion7());
        var customerRes = await c.PostAsJsonAsync("/api/v1/customers", new { type = "Individual", name = "Ana Paula", phone = "11977778888" });
        customerRes.EnsureSuccessStatusCode();
        var customerId = await customerRes.Content.ReadFromJsonAsync<Guid>();

        var camisaM = await Item(c, "Camisa M", 80m, trackStock: false);
        var camisaG = await Item(c, "Camisa G", 80m, trackStock: false);

        // Pedido original pago
        var order = await Send(await c.PostAsJsonAsync(Orders, new
        {
            channel = "Pos",
            serviceType = "Counter",
            customerId,
            lines = new[] { new { itemId = camisaM, quantity = 1 } },
            place = true
        }), HttpStatusCode.Created);

        (await c.PostAsJsonAsync($"{Orders}/{order.Id}/payments", new { method = "Pix", amount = 80m })).EnsureSuccessStatusCode();

        // Troca: devolve Camisa M e leva Camisa G de mesmo valor
        var exchangeRes = await c.PostAsJsonAsync($"{Orders}/{order.Id}/exchanges", new
        {
            reason = "Troca por tamanho maior",
            returnedLines = new[]
            {
                new { itemId = camisaM, quantity = 1m, destination = "Restock" }
            },
            newLines = new[]
            {
                new { itemId = camisaG, quantity = 1m }
            }
        });

        exchangeRes.StatusCode.ShouldBe(HttpStatusCode.OK, await exchangeRes.Content.ReadAsStringAsync());
        var exchange = await exchangeRes.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();

        var ret = exchange.GetProperty("return");
        var newOrder = exchange.GetProperty("newOrder");

        // Vinculadas
        ret.GetProperty("orderId").GetString().ShouldBe(order.Id.ToString());
        ret.GetProperty("exchangeOrderId").GetString().ShouldBe(newOrder.GetProperty("id").GetString());

        // Sem nova cobrança (valor igual: Total R$ 80, Pago R$ 80, Saldo R$ 0)
        newOrder.GetProperty("total").GetDecimal().ShouldBe(80m);
        newOrder.GetProperty("paid").GetDecimal().ShouldBe(80m);
        newOrder.GetProperty("balance").GetDecimal().ShouldBe(0m);
        newOrder.GetProperty("paymentStatus").GetString().ShouldBe("Paid");
    }

    [Fact]
    public async Task Pagamento_de_pedido_com_vale_troca_debita_saldo_do_cliente()
    {
        var c = Owner(Guid.CreateVersion7());
        var customerRes = await c.PostAsJsonAsync("/api/v1/customers", new { type = "Individual", name = "Bruno Lima", phone = "11966665555" });
        customerRes.EnsureSuccessStatusCode();
        var customerId = await customerRes.Content.ReadFromJsonAsync<Guid>();

        var itemOriginal = await Item(c, "Casaco", 150m, trackStock: false);
        var itemNovo = await Item(c, "Calça", 100m, trackStock: false);

        // Pedido 1 pago e devolvido para gerar crédito de R$ 150
        var order1 = await Send(await c.PostAsJsonAsync(Orders, new
        {
            channel = "Pos",
            serviceType = "Counter",
            customerId,
            lines = new[] { new { itemId = itemOriginal, quantity = 1 } },
            place = true
        }), HttpStatusCode.Created);

        (await c.PostAsJsonAsync($"{Orders}/{order1.Id}/payments", new { method = "Cash", amount = 150m, received = 150m })).EnsureSuccessStatusCode();
        (await c.PostAsJsonAsync($"{Orders}/{order1.Id}/returns", new
        {
            reason = "Devolução total",
            refundMethod = "StoreCredit",
            lines = new[] { new { itemId = itemOriginal, quantity = 1m, destination = "Restock" } }
        })).EnsureSuccessStatusCode();

        // Saldo do cliente é R$ 150,00
        var credit = await c.GetFromJsonAsync<System.Text.Json.JsonElement>($"/api/v1/sales/customers/{customerId}/store-credit");
        credit.GetProperty("balance").GetDecimal().ShouldBe(150m);

        // Novo pedido de R$ 100
        var order2 = await Send(await c.PostAsJsonAsync(Orders, new
        {
            channel = "Pos",
            serviceType = "Counter",
            customerId,
            lines = new[] { new { itemId = itemNovo, quantity = 1 } },
            place = true
        }), HttpStatusCode.Created);

        // Paga usando StoreCredit
        var payRes = await c.PostAsJsonAsync($"{Orders}/{order2.Id}/payments", new { method = "StoreCredit", amount = 100m });
        payRes.EnsureSuccessStatusCode();

        // Pedido 2 fica pago
        var order2Updated = (await c.GetFromJsonAsync<Order>($"{Orders}/{order2.Id}"))!;
        order2Updated.Paid.ShouldBe(100m);
        order2Updated.Balance.ShouldBe(0m);
        order2Updated.PaymentStatus.ShouldBe("Paid");

        // Saldo restante do cliente: R$ 50,00
        var creditAfter = await c.GetFromJsonAsync<System.Text.Json.JsonElement>($"/api/v1/sales/customers/{customerId}/store-credit");
        creditAfter.GetProperty("balance").GetDecimal().ShouldBe(50m);
    }

    [Fact]
    public async Task StoreCredit_respeita_concorrencia_em_pagamentos_simultaneos()
    {
        var c = Owner(Guid.CreateVersion7());
        var customerRes = await c.PostAsJsonAsync("/api/v1/customers", new { type = "Individual", name = "Marcos Concorrente", phone = "11955554444" });
        customerRes.EnsureSuccessStatusCode();
        var customerId = await customerRes.Content.ReadFromJsonAsync<Guid>();

        var itemBase = await Item(c, "Item Credito", 100m, trackStock: false);

        // Gera saldo inicial de R$ 100 via devolução
        var baseOrder = await Send(await c.PostAsJsonAsync(Orders, new
        {
            channel = "Pos",
            serviceType = "Counter",
            customerId,
            lines = new[] { new { itemId = itemBase, quantity = 1 } },
            place = true
        }), HttpStatusCode.Created);

        (await c.PostAsJsonAsync($"{Orders}/{baseOrder.Id}/payments", new { method = "Cash", amount = 100m, received = 100m })).EnsureSuccessStatusCode();
        (await c.PostAsJsonAsync($"{Orders}/{baseOrder.Id}/returns", new
        {
            reason = "Crédito inicial",
            refundMethod = "StoreCredit",
            lines = new[] { new { itemId = itemBase, quantity = 1m, destination = "Loss" } }
        })).EnsureSuccessStatusCode();

        // Saldo confirmado: R$ 100,00
        var credit = await c.GetFromJsonAsync<System.Text.Json.JsonElement>($"/api/v1/sales/customers/{customerId}/store-credit");
        credit.GetProperty("balance").GetDecimal().ShouldBe(100m);

        // Cria dois pedidos de R$ 70 cada
        var item70 = await Item(c, "Item 70", 70m, trackStock: false);
        var orderA = await Send(await c.PostAsJsonAsync(Orders, new
        {
            channel = "Pos",
            serviceType = "Counter",
            customerId,
            lines = new[] { new { itemId = item70, quantity = 1 } },
            place = true
        }), HttpStatusCode.Created);

        var orderB = await Send(await c.PostAsJsonAsync(Orders, new
        {
            channel = "Pos",
            serviceType = "Counter",
            customerId,
            lines = new[] { new { itemId = item70, quantity = 1 } },
            place = true
        }), HttpStatusCode.Created);

        // Dispara pagamento de R$ 70 em ambos simultaneamente (total R$ 140 > saldo R$ 100)
        var payA = c.PostAsJsonAsync($"{Orders}/{orderA.Id}/payments", new { method = "StoreCredit", amount = 70m });
        var payB = c.PostAsJsonAsync($"{Orders}/{orderB.Id}/payments", new { method = "StoreCredit", amount = 70m });

        var responses = await Task.WhenAll(payA, payB);

        // Exatamente um deve ter sucesso (200) e o outro deve falhar (400 ou 409 por conflito de concorrência)
        responses.Count(r => r.IsSuccessStatusCode).ShouldBe(1);
        responses.Count(r => !r.IsSuccessStatusCode).ShouldBe(1);

        var failed = responses.Single(r => !r.IsSuccessStatusCode);
        failed.StatusCode.ShouldBeOneOf(HttpStatusCode.BadRequest, HttpStatusCode.Conflict);

        // Saldo restante no final deve ser exatamente R$ 30,00 (100 - 70)
        var finalCredit = await c.GetFromJsonAsync<System.Text.Json.JsonElement>($"/api/v1/sales/customers/{customerId}/store-credit");
        finalCredit.GetProperty("balance").GetDecimal().ShouldBe(30m);
    }

    [Fact]
    public async Task F3_BE_13_recibo_em_pdf_termico_e_a4_e_envio_por_whatsapp()
    {
        var tenant = Guid.CreateVersion7();
        var c = Owner(tenant);

        var item = await Item(c, "Pizza Margherita", 60m, trackStock: false);
        var orderResp = await c.PostAsJsonAsync(Orders, new
        {
            channel = "Phone",
            serviceType = "Takeout",
            customerName = "João da Silva",
            customerPhone = "+5511988887777",
            lines = new[] { new { itemId = item, quantity = 2 } },
            place = true
        });
        orderResp.StatusCode.ShouldBe(HttpStatusCode.Created);
        var order = (await orderResp.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>())!;
        var orderId = order.GetProperty("id").GetGuid();

        // Paga no Pix
        (await c.PostAsJsonAsync($"{Orders}/{orderId}/payments", new { method = "Pix", amount = 120m })).EnsureSuccessStatusCode();

        // 1. Gera recibo térmico em PDF
        var thermalResp = await c.GetAsync($"{Orders}/{orderId}/receipt?format=thermal");
        thermalResp.StatusCode.ShouldBe(HttpStatusCode.OK);
        thermalResp.Content.Headers.ContentType!.MediaType.ShouldBe("application/pdf");
        var thermalBytes = await thermalResp.Content.ReadAsByteArrayAsync();
        thermalBytes.Length.ShouldBeGreaterThan(100);
        System.Text.Encoding.ASCII.GetString(thermalBytes[..8]).ShouldStartWith("%PDF-");

        // 2. Gera recibo A4 em PDF
        var a4Resp = await c.GetAsync($"{Orders}/{orderId}/receipt?format=a4");
        a4Resp.StatusCode.ShouldBe(HttpStatusCode.OK);
        a4Resp.Content.Headers.ContentType!.MediaType.ShouldBe("application/pdf");
        var a4Bytes = await a4Resp.Content.ReadAsByteArrayAsync();
        a4Bytes.Length.ShouldBeGreaterThan(100);
        System.Text.Encoding.ASCII.GetString(a4Bytes[..8]).ShouldStartWith("%PDF-");

        // 3. Envio do comprovante de pedido por WhatsApp
        var sendOrderResp = await c.PostAsJsonAsync($"{Orders}/{orderId}/send-whatsapp", new { phone = "+5511988887777" });
        sendOrderResp.StatusCode.ShouldBe(HttpStatusCode.OK);
        var orderWhatsAppResult = await sendOrderResp.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
        orderWhatsAppResult.GetProperty("status").GetString().ShouldBe("Queued");
        orderWhatsAppResult.GetProperty("recipient").GetString().ShouldBe("+5511988887777");

        // 4. Cria orçamento e envia por WhatsApp
        var quoteResp = await c.PostAsJsonAsync("/api/v1/sales/quotes", new
        {
            customerName = "Maria Oliveira",
            customerPhone = "+5511977776666",
            lines = new[] { new { itemId = item, quantity = 1 } }
        });
        quoteResp.StatusCode.ShouldBe(HttpStatusCode.Created);
        var quoteId = (await quoteResp.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>()).GetProperty("id").GetGuid();

        var sendQuoteResp = await c.PostAsJsonAsync($"/api/v1/sales/quotes/{quoteId}/send-whatsapp", new { });
        sendQuoteResp.StatusCode.ShouldBe(HttpStatusCode.OK);
        var quoteWhatsAppResult = await sendQuoteResp.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
        quoteWhatsAppResult.GetProperty("status").GetString().ShouldBe("Queued");
        quoteWhatsAppResult.GetProperty("recipient").GetString().ShouldBe("+5511977776666");

        // 5. Verifica que as notificações foram enfileiradas no módulo Notifications
        var notifMessages = await c.GetFromJsonAsync<List<System.Text.Json.JsonElement>>("/api/v1/notifications/messages");
        notifMessages.ShouldNotBeNull();
        notifMessages.ShouldContain(m => m.GetProperty("referenceType").GetString() == "Order" && m.GetProperty("referenceId").GetGuid() == orderId);
        notifMessages.ShouldContain(m => m.GetProperty("referenceType").GetString() == "Quote" && m.GetProperty("referenceId").GetGuid() == quoteId);
    }
}
