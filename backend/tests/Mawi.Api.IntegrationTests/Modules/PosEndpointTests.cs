using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Mawi.Api.IntegrationTests.Infrastructure;
using Mawi.Infrastructure.Outbox;
using Mawi.Modules.Fiscal.Infrastructure;
using Mawi.Modules.Pos.Domain;
using Mawi.Modules.Sales.Infrastructure;
using Shouldly;
using Xunit;

namespace Mawi.Api.IntegrationTests.Modules;

public sealed class PosDomainTests
{
    [Fact]
    public void CA_POS_05_etiqueta_de_balanca_com_preco_embutido()
    {
        var label = ScaleLabels.Parse("2001230015909", new ScaleLabelSettings()).ShouldNotBeNull();
        label.ItemCode.ShouldBe("00123");
        label.Price.ShouldBe(15.90m);
        ScaleLabels.QuantityFor(label, 31.80m).ShouldBe(0.5m);

        ScaleLabels.Parse("2001230015908", new ScaleLabelSettings()).ShouldBeNull(); // dígito verificador errado
        var weight = ScaleLabels.Parse("2001230015909", new ScaleLabelSettings(Mode: ScaleLabelMode.Weight))!;
        weight.WeightKg.ShouldBe(1.590m);
    }

    [Fact]
    public void CA_POS_04_fechamento_com_falta_de_8_reais()
    {
        var now = DateTimeOffset.UtcNow;
        var s = CashSession.Open(Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), "Caixa", 100m, now).Value;
        s.RegisterSale(Guid.CreateVersion7(), [new MethodTotal("Cash", 470m), new MethodTotal("Pix", 30m)], now, null);
        s.Move(CashMovementKind.Withdrawal, 100m, "Depósito no banco", now, null, null).IsSuccess.ShouldBeTrue();
        s.Move(CashMovementKind.Supply, 50m, "Troco", now, null, null).IsSuccess.ShouldBeTrue();
        s.ExpectedCashNow().ShouldBe(520m);
        s.Close([new CashCount(200m, 2), new CashCount(100m, 1), new CashCount(10m, 1), new CashCount(2m, 1)], blind: true, null, now).IsSuccess.ShouldBeTrue();
        s.CountedCash.ShouldBe(512m);
        s.Difference.ShouldBe(-8m);
        s.RegisterSale(Guid.CreateVersion7(), [new MethodTotal("Cash", 1m)], now, null).IsFailure.ShouldBeTrue(); // RN-POS-01
    }
}

[Collection(ApiCollection.Name)]
public sealed class PosEndpointTests(ApiFixture fixture)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static async Task<JsonElement> Ok(HttpResponseMessage r)
    {
        var body = await r.Content.ReadAsStringAsync();
        r.IsSuccessStatusCode.ShouldBeTrue(body);
        return string.IsNullOrEmpty(body) ? default : JsonSerializer.Deserialize<JsonElement>(body, Json);
    }

    private sealed record World(Guid Tenant, HttpClient Owner, HttpClient Cashier, Guid Terminal, Guid A, Guid B, Guid C, Guid Bulk);

    private async Task<string> LoginAsync(string email, string password)
    {
        var r = await fixture.Factory.CreateClient().PostAsJsonAsync("/api/v1/auth/login", new { login = email, password });
        return (await Ok(r)).GetProperty("accessToken").GetString()!;
    }

    private static HttpClient Bearer(HttpClient c, string token)
    {
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return c;
    }

    private async Task<World> WorldAsync(decimal cashLimit = 1000m)
    {
        var email = $"dono.pdv.{Guid.NewGuid():N}@teste.com";
        var tenant = await fixture.Factory.CreateTenantWithOwnerAsync(email);
        var owner = Bearer(fixture.Factory.CreateClient(), await LoginAsync(email, "Senha123"));
        (await owner.PutAsJsonAsync("/api/v1/me/pin", new { currentPassword = "Senha123", pin = "4321" })).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var roles = await owner.GetFromJsonAsync<List<JsonElement>>("/api/v1/identity/roles", Json);
        var cashierRole = roles!.Single(r => r.GetProperty("systemCode").GetString() == "cashier").GetProperty("id").GetGuid();
        var cashierEmail = $"caixa.{Guid.NewGuid():N}@teste.com";
        (await owner.PostAsJsonAsync("/api/v1/identity/members", new { name = "Carla Caixa", email = cashierEmail, password = "Caixa1234", roleIds = new[] { cashierRole } })).EnsureSuccessStatusCode();
        var cashier = Bearer(fixture.Factory.CreateClient(), await LoginAsync(cashierEmail, "Caixa1234"));

        async Task<Guid> Item(string name, decimal price, string? sku = null, string? barcode = null, bool fractional = false) =>
            await (await owner.PostAsJsonAsync("/api/v1/catalog/items", new { type = "Product", name, sku, price, unit = fractional ? "KG" : "UN", fractional, trackStock = false, barcodes = barcode is null ? Array.Empty<string>() : [barcode], channels = new[] { "pos" }, fiscal = new { ncm = "19059090", cfop = "5102", origin = 0, taxCode = "102" } })).Content.ReadFromJsonAsync<Guid>();
        var a = await Item("Pão de queijo", 10.00m, barcode: "7891000100103");
        var b = await Item("Café torrado", 15.50m, barcode: "7891000200209");
        var c = await Item("Leite", 18.20m, barcode: "7891000300305");
        var bulk = await Item("Queijo minas (kg)", 31.80m, sku: "00123", fractional: true);

        await Ok(await owner.PostAsync("/api/v1/fiscal/rules/presets", null));
        var terminal = await Ok(await owner.PostAsJsonAsync("/api/v1/pos/terminals", new { name = "Caixa 1", settings = new { paperWidth = 80, openDrawer = true, quickMode = false, issueNfce = true, cashLimit, discountLimitPercent = 10m } }));
        var terminalId = terminal.GetProperty("id").GetGuid();
        var code = (await Ok(await owner.PostAsync($"/api/v1/pos/terminals/{terminalId}/pairing-code", null))).GetProperty("code").GetString();
        var paired = await Ok(await cashier.PostAsJsonAsync("/api/v1/pos/terminals/pair", new { code, deviceName = "Tablet do balcão" }));
        cashier.DefaultRequestHeaders.Add("X-Pos-Device", paired.GetProperty("deviceKey").GetString());
        (await cashier.PostAsJsonAsync("/api/v1/pos/terminals/pair", new { code, deviceName = "Outro" })).StatusCode.ShouldBe(HttpStatusCode.BadRequest); // código de uso único
        return new World(tenant, owner, cashier, terminalId, a, b, c, bulk);
    }

    private static object Sale(World w, Guid clientId, object[] lines, object[] payments, object? extra = null) => new
    {
        clientId,
        terminalId = w.Terminal,
        lines,
        payments,
        customerId = (Guid?)null,
        customerName = (string?)null,
        customerDocument = (string?)null,
        discountAmount = (decimal?)null,
        discountPercent = extra is decimal p ? p : (decimal?)null,
        discountReason = extra is decimal ? "Cliente fiel" : null,
        supervisorToken = (string?)null,
        soldAt = (DateTimeOffset?)null,
        offline = false,
    };

    private async Task OpenAsync(World w, decimal amount = 100m) =>
        await Ok(await w.Cashier.PostAsJsonAsync($"/api/v1/pos/terminals/{w.Terminal}/session/open", new { openingAmount = amount, operatorName = "Carla" }));

    [Fact]
    public async Task CA_POS_01_tres_itens_pagos_com_50_em_dinheiro_mostram_troco_de_6_30()
    {
        var w = await WorldAsync();

        // RN-POS-01: sem caixa aberto não vende.
        (await w.Cashier.PostAsJsonAsync("/api/v1/pos/sales", Sale(w, Guid.CreateVersion7(), [new { itemId = w.A, quantity = 1m }], [new { method = "Cash", amount = 10m }])))
            .StatusCode.ShouldBe(HttpStatusCode.Conflict);
        await OpenAsync(w);

        var lookup = await Ok(await w.Cashier.GetAsync($"/api/v1/pos/terminals/{w.Terminal}/lookup?code=7891000200209"));
        lookup.GetProperty("item").GetProperty("id").GetGuid().ShouldBe(w.B);

        var lines = new object[] { new { itemId = w.A, quantity = 1m }, new { itemId = w.B, quantity = 1m }, new { itemId = w.C, quantity = 1m } };
        var preview = await Ok(await w.Cashier.PostAsJsonAsync("/api/v1/pos/sales/preview", new { lines }));
        preview.GetProperty("total").GetDecimal().ShouldBe(43.70m);

        var started = DateTimeOffset.UtcNow;
        var sale = await Ok(await w.Cashier.PostAsJsonAsync("/api/v1/pos/sales", Sale(w, Guid.CreateVersion7(), lines, [new { method = "Cash", amount = 43.70m, received = 50m }])));
        (DateTimeOffset.UtcNow - started).ShouldBeLessThan(TimeSpan.FromSeconds(2));
        sale.GetProperty("total").GetDecimal().ShouldBe(43.70m);
        sale.GetProperty("change").GetDecimal().ShouldBe(6.30m);
        sale.GetProperty("number").GetInt64().ShouldBeGreaterThan(0);

        // Valor do pagamento diferente do total do servidor é recusado (RN-POS-03).
        var wrong = await w.Cashier.PostAsJsonAsync("/api/v1/pos/sales", Sale(w, Guid.CreateVersion7(), lines, [new { method = "Cash", amount = 40m, received = 50m }]));
        (await wrong.Content.ReadAsStringAsync()).ShouldContain("pos.payment_mismatch");
        // Troco só em dinheiro (RN-POS-02).
        (await (await w.Cashier.PostAsJsonAsync("/api/v1/pos/sales", Sale(w, Guid.CreateVersion7(), lines, [new { method = "Pix", amount = 43.70m, received = 50m }]))).Content.ReadAsStringAsync()).ShouldContain("pos.change_only_cash");

        // Cupom vai para a fila do agente de impressão, abrindo a gaveta (venda em dinheiro).
        var jobs = await Ok(await w.Cashier.GetAsync($"/api/v1/pos/terminals/{w.Terminal}/print-jobs"));
        var receipt = jobs.EnumerateArray().First(j => j.GetProperty("kind").GetString() == "Receipt");
        receipt.GetProperty("openDrawer").GetBoolean().ShouldBeTrue();
        receipt.GetProperty("lines").ToString().ShouldContain("Troco");
    }

    [Fact]
    public async Task CA_POS_02_pix_mais_cartao_registra_dois_pagamentos_e_uma_nfce_com_os_dois_meios()
    {
        var w = await WorldAsync();
        await Ok(await w.Owner.GetAsync("/api/v1/fiscal/config"));
        await OpenAsync(w);
        var sale = await Ok(await w.Cashier.PostAsJsonAsync("/api/v1/pos/sales", Sale(w, Guid.CreateVersion7(), [new { itemId = w.A, quantity = 10m }], [new { method = "Pix", amount = 60m }, new { method = "CreditCard", amount = 40m, reference = "VISA NSU 123456" }])));
        sale.GetProperty("total").GetDecimal().ShouldBe(100m);
        sale.GetProperty("invoices").EnumerateArray().ShouldHaveSingleItem().GetProperty("type").GetString().ShouldBe("Nfce");

        var order = await Ok(await w.Owner.GetAsync($"/api/v1/sales/orders/{sale.GetProperty("orderId").GetGuid()}"));
        order.GetProperty("payments").GetArrayLength().ShouldBe(2);
        order.GetProperty("status").GetString().ShouldBe("Completed");

        var scopes = fixture.Factory.Services.GetRequiredService<IServiceScopeFactory>();
        for (var i = 0; i < 40 && await OutboxProcessor<FiscalDbContext>.ProcessBatchAsync(scopes, NullLogger.Instance, CancellationToken.None) > 0; i++)
        {
        }

        var docs = await Ok(await w.Owner.GetAsync($"/api/v1/fiscal/orders/{sale.GetProperty("orderId").GetGuid()}/documents"));
        docs.EnumerateArray().ShouldHaveSingleItem().GetProperty("status").GetString().ShouldBe("Authorized");

        var session = await Ok(await w.Cashier.GetAsync($"/api/v1/pos/terminals/{w.Terminal}/session"));
        session.GetProperty("sales").GetInt32().ShouldBe(1);
    }

    [Fact]
    public async Task CA_POS_03_vinte_vendas_offline_sobem_uma_unica_vez()
    {
        var w = await WorldAsync();
        await OpenAsync(w);
        for (var i = 0; i < 2; i++)
        {
            await Ok(await w.Cashier.PostAsJsonAsync("/api/v1/pos/sales", Sale(w, Guid.CreateVersion7(), [new { itemId = w.A, quantity = 1m }], [new { method = "Cash", amount = 10m, received = 10m }])));
        }

        var batch = Enumerable.Range(0, 20).Select(_ => Sale(w, Guid.CreateVersion7(), [new { itemId = w.A, quantity = 1m }], [new { method = "Cash", amount = 10m, received = 10m }])).ToArray();

        // A fila de eventos (pedido pago → financeiro) roda junto com o lote: os dois lançam na mesma conta "Caixa Geral".
        var scopes = fixture.Factory.Services.GetRequiredService<IServiceScopeFactory>();
        using var stop = new CancellationTokenSource();
        var outbox = Task.Run(async () =>
        {
            while (!stop.IsCancellationRequested)
            {
                await OutboxProcessor<SalesDbContext>.ProcessBatchAsync(scopes, NullLogger.Instance, CancellationToken.None);
            }
        });
        var first = await Ok(await w.Cashier.PostAsJsonAsync("/api/v1/pos/sales/batch", new { sales = batch }));
        await stop.CancelAsync();
        await outbox;
        first.EnumerateArray().ShouldAllBe(r => r.GetProperty("ok").GetBoolean());

        // Conexão caiu antes da resposta: o aparelho reenvia tudo.
        var again = await Ok(await w.Cashier.PostAsJsonAsync("/api/v1/pos/sales/batch", new { sales = batch }));
        again.EnumerateArray().ShouldAllBe(r => r.GetProperty("ok").GetBoolean());

        var sales = await Ok(await w.Cashier.GetAsync($"/api/v1/pos/terminals/{w.Terminal}/sales"));
        sales.GetArrayLength().ShouldBe(22);
        sales.EnumerateArray().Count(s => s.GetProperty("offline").GetBoolean()).ShouldBe(20);
        var orders = await Ok(await w.Owner.GetAsync("/api/v1/sales/orders?pageSize=100"));
        orders.GetProperty("totalCount").GetInt64().ShouldBeGreaterThanOrEqualTo(22);

        // Cada venda entra uma única vez no saldo: o evento "pedido pago" não repete o recebimento já lançado pela venda.
        for (var i = 0; i < 40 && await OutboxProcessor<SalesDbContext>.ProcessBatchAsync(scopes, NullLogger.Instance, CancellationToken.None) > 0; i++)
        {
        }

        var accounts = await Ok(await w.Owner.GetAsync("/api/v1/finance/accounts"));
        accounts.EnumerateArray().Sum(a => a.GetProperty("balance").GetDecimal()).ShouldBe(220m);
    }

    [Fact]
    public async Task CA_POS_04_fechamento_cego_registra_quebra_de_caixa_no_financeiro()
    {
        var w = await WorldAsync();
        await OpenAsync(w, 100m);
        await Ok(await w.Cashier.PostAsJsonAsync("/api/v1/pos/sales", Sale(w, Guid.CreateVersion7(), [new { itemId = w.A, quantity = 47m }], [new { method = "Cash", amount = 470m, received = 500m }])));
        await Ok(await w.Cashier.PostAsJsonAsync($"/api/v1/pos/terminals/{w.Terminal}/session/movements", new { kind = "withdrawal", amount = 100m, reason = "Depósito no banco" }));
        await Ok(await w.Cashier.PostAsJsonAsync($"/api/v1/pos/terminals/{w.Terminal}/session/movements", new { kind = "supply", amount = 50m, reason = "Reforço de troco" }));

        // Conferência cega: o operador não vê o esperado antes de contar.
        var during = await Ok(await w.Cashier.GetAsync($"/api/v1/pos/terminals/{w.Terminal}/session"));
        during.GetProperty("expectedCash").ValueKind.ShouldBe(JsonValueKind.Null);

        var closed = await Ok(await w.Cashier.PostAsJsonAsync($"/api/v1/pos/terminals/{w.Terminal}/session/close", new
        {
            count = new[] { new { denomination = 200m, quantity = 2 }, new { denomination = 100m, quantity = 1 }, new { denomination = 10m, quantity = 1 }, new { denomination = 2m, quantity = 1 } },
            blind = true,
            notes = (string?)null,
        }));
        closed.GetProperty("expectedCash").GetDecimal().ShouldBe(520m);
        closed.GetProperty("countedCash").GetDecimal().ShouldBe(512m);
        closed.GetProperty("difference").GetDecimal().ShouldBe(-8m);

        var accounts = await Ok(await w.Owner.GetAsync("/api/v1/finance/accounts"));
        var found = false;
        foreach (var account in accounts.EnumerateArray())
        {
            var statement = await w.Owner.GetStringAsync($"/api/v1/finance/accounts/{account.GetProperty("id").GetGuid()}/statement");
            found |= statement.Contains("Quebra de caixa", StringComparison.Ordinal);
        }

        found.ShouldBeTrue();
        (await Ok(await w.Cashier.GetAsync($"/api/v1/pos/terminals/{w.Terminal}/session/suggested-opening"))).GetDecimal().ShouldBe(512m);
    }

    [Fact]
    public async Task CA_POS_05_etiqueta_de_balanca_adiciona_o_item_com_o_preco_da_etiqueta()
    {
        var w = await WorldAsync();
        await OpenAsync(w);
        var lookup = await Ok(await w.Cashier.GetAsync($"/api/v1/pos/terminals/{w.Terminal}/lookup?code=2001230015909"));
        lookup.GetProperty("item").GetProperty("id").GetGuid().ShouldBe(w.Bulk);
        lookup.GetProperty("labelPrice").GetDecimal().ShouldBe(15.90m);
        lookup.GetProperty("quantity").GetDecimal().ShouldBe(0.5m);
        lookup.GetProperty("source").GetString().ShouldBe("scale");

        var sale = await Ok(await w.Cashier.PostAsJsonAsync("/api/v1/pos/sales", Sale(w, Guid.CreateVersion7(), [new { itemId = w.Bulk, quantity = 0.5m }], [new { method = "Cash", amount = 15.90m }])));
        sale.GetProperty("total").GetDecimal().ShouldBe(15.90m);
    }

    [Fact]
    public async Task CA_POS_06_desconto_de_25_porcento_pede_autorizacao_e_aplica_com_pin_do_gerente()
    {
        var w = await WorldAsync(cashLimit: 50m);
        await OpenAsync(w);
        var lines = new object[] { new { itemId = w.A, quantity = 10m } };
        var denied = await w.Cashier.PostAsJsonAsync("/api/v1/pos/sales", Sale(w, Guid.CreateVersion7(), lines, [new { method = "Cash", amount = 75m }], 25m));
        denied.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await denied.Content.ReadAsStringAsync()).ShouldContain("pos.supervisor_required");

        var stepUp = await Ok(await w.Cashier.PostAsJsonAsync("/api/v1/identity/step-up", new { pin = "4321", permission = "pos.cash.supervise" }));
        var token = stepUp.GetProperty("authorizationToken").GetString();
        var body = JsonSerializer.SerializeToNode(Sale(w, Guid.CreateVersion7(), lines, [new { method = "Cash", amount = 75m }], 25m))!;
        body["supervisorToken"] = token;
        var sale = await Ok(await w.Cashier.PostAsJsonAsync("/api/v1/pos/sales", body));
        sale.GetProperty("total").GetDecimal().ShouldBe(75m);

        // Token de supervisor de outra permissão não vale; sangria acima do limite também pede PIN.
        (await w.Cashier.PostAsJsonAsync($"/api/v1/pos/terminals/{w.Terminal}/session/movements", new { kind = "withdrawal", amount = 60m, reason = "Banco" })).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        await Ok(await w.Cashier.PostAsJsonAsync($"/api/v1/pos/terminals/{w.Terminal}/session/movements", new { kind = "withdrawal", amount = 60m, reason = "Banco", supervisorToken = token }));

        // Aparelho sem a chave do pareamento não opera o caixa.
        var other = fixture.Factory.ClientFor(w.Tenant, "pos.*");
        (await other.GetAsync($"/api/v1/pos/terminals/{w.Terminal}/session")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task F7_BE_06_agente_de_impressao_pega_so_os_trabalhos_do_seu_terminal()
    {
        var w = await WorldAsync();
        var created = await Ok(await w.Owner.PostAsJsonAsync($"/api/v1/pos/terminals/{w.Terminal}/agents", new { name = "PC do caixa" }));
        var key = created.GetProperty("key").GetString()!;
        await Ok(await w.Cashier.PostAsync($"/api/v1/pos/terminals/{w.Terminal}/print-test", null));

        var agent = fixture.Factory.CreateClient();
        agent.DefaultRequestHeaders.Add("X-Agent-Key", key);
        var job = await Ok(await agent.GetAsync("/api/v1/agent/jobs/next"));
        job.GetProperty("kind").GetString().ShouldBe("Test");
        job.GetProperty("paperWidth").GetInt32().ShouldBe(80);
        (await agent.PostAsJsonAsync($"/api/v1/agent/jobs/{job.GetProperty("id").GetGuid()}/result", new { ok = true })).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await agent.GetStringAsync("/api/v1/agent/jobs/next")).ShouldBeOneOf("", "null");

        var stranger = fixture.Factory.CreateClient();
        stranger.DefaultRequestHeaders.Add("X-Agent-Key", "pa_chave_inventada");
        (await stranger.GetAsync("/api/v1/agent/jobs/next")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }
}

[Collection(ApiCollection.Name)]
public sealed class PermissionWildcardTests(ApiFixture fixture)
{
    /// <summary>Regressão: papéis padrão usam curingas ("sales.*", "foodservice.tables.*"); a API precisa aceitá-los.</summary>
    [Fact]
    public async Task Papel_com_curinga_libera_so_as_permissoes_do_prefixo()
    {
        var tenant = Guid.CreateVersion7();
        (await fixture.Factory.ClientFor(tenant, "sales.*").GetAsync("/api/v1/sales/orders")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await fixture.Factory.ClientFor(tenant, "sales.orders.*").GetAsync("/api/v1/sales/orders")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await fixture.Factory.ClientFor(tenant, "sales.*").GetAsync("/api/v1/catalog/items")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await fixture.Factory.ClientFor(tenant, "sale.*").GetAsync("/api/v1/sales/orders")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }
}
