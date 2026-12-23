using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Web;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Mawi.Api.IntegrationTests.Infrastructure;
using Mawi.Application.Abstractions;
using Mawi.Infrastructure.Jobs;
using Mawi.Modules.Payments.Infrastructure;

namespace Mawi.Api.IntegrationTests.Modules;

/// <summary>Pix real pelo Mercado Pago de cada loja (SPEC-PAY-001, etapa A).</summary>
[Collection(ApiCollection.Name)]
public sealed class MercadoPagoPaymentsTests(ApiFixture fixture)
{
    private const string Account = "/api/v1/payments/account";

    private sealed record Shop(Guid Tenant, HttpClient Owner, string Seller);

    private FakeMercadoPago Mp => fixture.Factory.Services.GetRequiredService<FakeMercadoPago>();

    private static async Task<string> StartAsync(HttpClient owner)
    {
        var r = await owner.PostAsync($"{Account}/mercadopago/authorize", null);
        r.StatusCode.ShouldBe(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
        var url = new Uri((await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("url").GetString()!);
        var query = HttpUtility.ParseQueryString(url.Query);
        query["code_challenge_method"].ShouldBe("S256");
        return query["state"]!;
    }

    private static Task<HttpResponseMessage> ConnectAsync(HttpClient owner, string seller, string state) =>
        owner.PostAsJsonAsync($"{Account}/mercadopago/connect", new { code = $"conta-{seller}", state });

    private async Task<Shop> ConnectedShopAsync(string? seller = null)
    {
        var tenant = Guid.CreateVersion7();
        var owner = fixture.Factory.ClientFor(tenant, "*");
        seller ??= Guid.NewGuid().ToString("N");
        (await ConnectAsync(owner, seller, await StartAsync(owner))).StatusCode.ShouldBe(HttpStatusCode.OK);
        return new Shop(tenant, owner, seller);
    }

    private static async Task<Guid> OrderAsync(HttpClient c, decimal price = 100m)
    {
        var item = await c.PostAsJsonAsync("/api/v1/catalog/items", new { type = "Product", name = "Sapato", sku = $"P{Guid.NewGuid():N}"[..12], price, unit = "UN", trackStock = false });
        item.EnsureSuccessStatusCode();
        var r = await c.PostAsJsonAsync("/api/v1/sales/orders", new { channel = "Phone", serviceType = "Takeout", lines = new[] { new { itemId = await item.Content.ReadFromJsonAsync<Guid>(), quantity = 1 } }, place = true });
        r.EnsureSuccessStatusCode();
        return (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    private static Task<HttpResponseMessage> PixAsync(HttpClient c, Guid order, string? email = "ana@teste.com") =>
        c.PostAsJsonAsync("/api/v1/payments/charges/pix", new { orderId = order, payerEmail = email });

    private static async Task<Guid> ChargeAsync(HttpClient c, Guid order)
    {
        var r = await PixAsync(c, order);
        r.StatusCode.ShouldBe(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
        var json = await r.Content.ReadFromJsonAsync<JsonElement>();
        json.GetProperty("provider").GetString().ShouldBe("mercadopago");
        json.GetProperty("canSimulate").GetBoolean().ShouldBeFalse();
        json.GetProperty("pixCode").GetString()!.ShouldStartWith("00020126");
        return json.GetProperty("id").GetGuid();
    }

    private static async Task<JsonElement> GetOrder(HttpClient c, Guid order) => await c.GetFromJsonAsync<JsonElement>($"/api/v1/sales/orders/{order}");

    private static async Task ShouldBePaidOnce(HttpClient c, Guid order)
    {
        var o = await GetOrder(c, order);
        o.GetProperty("paymentStatus").GetString().ShouldBe("Paid");
        o.GetProperty("payments").GetArrayLength().ShouldBe(1);
    }

    private static async Task ShouldBeUnpaid(HttpClient c, Guid order) => (await GetOrder(c, order)).GetProperty("payments").GetArrayLength().ShouldBe(0);

    private async Task InTenantAsync(Guid tenant, Func<PaymentsDbContext, Task> work)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantContextSetter>().SetTenant(tenant);
        await work(scope.ServiceProvider.GetRequiredService<PaymentsDbContext>());
    }

    /// <summary>Envelhece as cobranças e roda as rotinas, como faz o Worker.</summary>
    private async Task RunRoutinesAsync(TimeSpan age, params Guid[] tenants)
    {
        foreach (var tenant in tenants)
        {
            await InTenantAsync(tenant, db => db.Charges.ExecuteUpdateAsync(x => x.SetProperty(c => c.CreatedOn, c => c.CreatedOn - age).SetProperty(c => c.ExpiresAt, c => c.ExpiresAt - age)));
        }

        var runner = new TenantRoutinesBackgroundService(fixture.Factory.Services.GetRequiredService<IServiceScopeFactory>(), NullLogger<TenantRoutinesBackgroundService>.Instance);
        await runner.RunForTenantsAsync(tenants, CancellationToken.None, force: true);
    }

    [Fact]
    public async Task CA_PAY_03_conecta_a_conta_e_guarda_os_tokens_cifrados()
    {
        var s = await ConnectedShopAsync();
        var raw = await s.Owner.GetStringAsync(Account);
        raw.ShouldContain("\"Connected\"");
        raw.ShouldNotContain("APP_USR");
        await InTenantAsync(s.Tenant, async db =>
        {
            var a = await db.Accounts.SingleAsync();
            a.AccessTokenCipher!.ShouldStartWith("v1.");
            a.RefreshTokenCipher!.ShouldStartWith("v1.");
            a.PublicKey.ShouldBe($"PK-{s.Seller}");
        });

        (await s.Owner.DeleteAsync(Account)).StatusCode.ShouldBe(HttpStatusCode.OK);
        await InTenantAsync(s.Tenant, async db => (await db.Accounts.SingleAsync()).AccessTokenCipher.ShouldBeNull());
    }

    [Fact]
    public async Task CA_PAY_04_autorizacao_repetida_vencida_ou_de_outra_pessoa_e_recusada()
    {
        var tenant = Guid.CreateVersion7();
        var owner = fixture.Factory.ClientFor(tenant, "*");
        var state = await StartAsync(owner);

        (await ConnectAsync(fixture.Factory.ClientFor(Guid.CreateVersion7(), "*"), "x", state)).StatusCode.ShouldBe(HttpStatusCode.BadRequest); // outra empresa
        (await ConnectAsync(fixture.Factory.ClientFor(tenant, "*"), "x", state)).StatusCode.ShouldBe(HttpStatusCode.BadRequest); // outro usuário
        (await ConnectAsync(owner, "x1", state)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ConnectAsync(owner, "x2", state)).StatusCode.ShouldBe(HttpStatusCode.BadRequest); // repetida

        var late = await StartAsync(owner);
        await InTenantAsync(tenant, db => db.OAuthStates.ExecuteUpdateAsync(x => x.SetProperty(o => o.ExpiresAt, DateTimeOffset.UtcNow.AddSeconds(-1))));
        (await ConnectAsync(owner, "x3", late)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await owner.GetFromJsonAsync<JsonElement>(Account)).GetProperty("accountId").GetString().ShouldBe("x1");

        var cashier = fixture.Factory.ClientFor(tenant, "sales.orders.write", "sales.orders.read");
        (await cashier.GetAsync(Account)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await cashier.PostAsync($"{Account}/mercadopago/authorize", null)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task CA_PAY_07_08_webhook_assinado_confirma_e_assinatura_errada_nao_muda_nada()
    {
        var s = await ConnectedShopAsync();
        var order = await OrderAsync(s.Owner);
        var charge = await ChargeAsync(s.Owner, order);
        var anon = fixture.Factory.CreateClient();

        // Aviso legítimo antes do pagamento: a consulta diz "aguardando" e nada muda.
        (await anon.SendAsync(FakeMercadoPago.Webhook(Mp.OrderOf(charge)))).StatusCode.ShouldBe(HttpStatusCode.OK);
        await ShouldBeUnpaid(s.Owner, order);

        Mp.Pay(charge);
        (await anon.SendAsync(FakeMercadoPago.Webhook(Mp.OrderOf(charge), new string('a', 64)))).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        await ShouldBeUnpaid(s.Owner, order);

        (await anon.SendAsync(FakeMercadoPago.Webhook(Mp.OrderOf(charge)))).StatusCode.ShouldBe(HttpStatusCode.OK);
        await ShouldBePaidOnce(s.Owner, order);

        // O botão "simular" não existe para cobrança real.
        (await s.Owner.PostAsync($"/api/v1/payments/charges/{charge}/simulate-paid", null)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task CA_PAY_09_valor_ou_referencia_diferente_nao_confirma()
    {
        var s = await ConnectedShopAsync();
        var order = await OrderAsync(s.Owner);
        var charge = await ChargeAsync(s.Owner, order);
        var anon = fixture.Factory.CreateClient();

        Mp.Pay(charge, "1.00");
        var mpOrder = Mp.OrderOf(charge);
        (await anon.SendAsync(FakeMercadoPago.Webhook(mpOrder))).IsSuccessStatusCode.ShouldBeFalse();
        await ShouldBeUnpaid(s.Owner, order);

        var webhook = FakeMercadoPago.Webhook(mpOrder);
        mpOrder.Paid = mpOrder.Total;
        mpOrder.Reference = Guid.NewGuid().ToString("N");
        (await anon.SendAsync(webhook)).IsSuccessStatusCode.ShouldBeFalse();
        await ShouldBeUnpaid(s.Owner, order);
    }

    [Fact]
    public async Task CA_PAY_10_avisos_simultaneos_geram_um_so_pagamento()
    {
        var s = await ConnectedShopAsync();
        var order = await OrderAsync(s.Owner);
        var charge = await ChargeAsync(s.Owner, order);
        Mp.Pay(charge);

        var anon = fixture.Factory.CreateClient();
        var all = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => anon.SendAsync(FakeMercadoPago.Webhook(Mp.OrderOf(charge)))));
        all.ShouldAllBe(r => r.StatusCode == HttpStatusCode.OK);
        await ShouldBePaidOnce(s.Owner, order);
    }

    [Fact]
    public async Task CA_PAY_11_aviso_perdido_e_confirmado_pela_rotina_em_cada_empresa()
    {
        var a = await ConnectedShopAsync();
        var b = await ConnectedShopAsync();
        var orderA = await OrderAsync(a.Owner);
        var orderB = await OrderAsync(b.Owner);
        Mp.Pay(await ChargeAsync(a.Owner, orderA));
        Mp.Pay(await ChargeAsync(b.Owner, orderB));

        await RunRoutinesAsync(TimeSpan.FromMinutes(6), a.Tenant, b.Tenant);
        await ShouldBePaidOnce(a.Owner, orderA);
        await ShouldBePaidOnce(b.Owner, orderB);
    }

    [Fact]
    public async Task CA_PAY_12_falha_passageira_pede_reenvio_e_o_reenvio_confirma()
    {
        var s = await ConnectedShopAsync();
        var order = await OrderAsync(s.Owner);
        var charge = await ChargeAsync(s.Owner, order);
        Mp.Pay(charge);
        var anon = fixture.Factory.CreateClient();

        Mp.Down[s.Seller] = true;
        (await anon.SendAsync(FakeMercadoPago.Webhook(Mp.OrderOf(charge)))).StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        await RunRoutinesAsync(TimeSpan.FromHours(1), s.Tenant); // vencida, mas sem resposta do PSP: não encerra
        await ShouldBeUnpaid(s.Owner, order);

        Mp.Down.TryRemove(s.Seller, out _);
        (await anon.SendAsync(FakeMercadoPago.Webhook(Mp.OrderOf(charge)))).StatusCode.ShouldBe(HttpStatusCode.OK);
        await ShouldBePaidOnce(s.Owner, order);
    }

    [Fact]
    public async Task CA_PAY_13_queda_ao_criar_nao_gera_cobranca_dupla()
    {
        var s = await ConnectedShopAsync();
        var order = await OrderAsync(s.Owner);
        Mp.DropNextCreate[s.Seller] = true;
        (await PixAsync(s.Owner, order)).IsSuccessStatusCode.ShouldBeFalse();

        var charge = await ChargeAsync(s.Owner, order);
        (await ChargeAsync(s.Owner, order)).ShouldBe(charge);
        Mp.Orders.Count(o => o.Seller == s.Seller).ShouldBe(1);
    }

    [Fact]
    public async Task RN_PAY_11_cliques_simultaneos_deixam_uma_so_cobranca_em_aberto()
    {
        var s = await ConnectedShopAsync();
        var order = await OrderAsync(s.Owner);
        var all = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => PixAsync(s.Owner, order)));
        all.ShouldAllBe(r => r.StatusCode == HttpStatusCode.OK || r.StatusCode == HttpStatusCode.Conflict);
        await ChargeAsync(s.Owner, order);
        Mp.Orders.Count(o => o.Seller == s.Seller).ShouldBe(1);
    }

    [Fact]
    public async Task CA_PAY_15_pix_pago_no_ultimo_minuto_vale_e_o_nao_pago_e_cancelado_no_psp()
    {
        var s = await ConnectedShopAsync();
        var paidOrder = await OrderAsync(s.Owner);
        var unpaidOrder = await OrderAsync(s.Owner);
        Mp.Pay(await ChargeAsync(s.Owner, paidOrder));
        var unpaid = await ChargeAsync(s.Owner, unpaidOrder);

        await RunRoutinesAsync(TimeSpan.FromHours(1), s.Tenant);
        await ShouldBePaidOnce(s.Owner, paidOrder);
        Mp.OrderOf(unpaid).Status.ShouldBe("canceled");
        (await s.Owner.GetFromJsonAsync<JsonElement>($"/api/v1/payments/charges/{unpaid}")).GetProperty("status").GetString().ShouldBe("Expired");
    }

    [Fact]
    public async Task CA_PAY_27_duas_lojas_com_a_mesma_conta_nao_se_misturam()
    {
        var seller = Guid.NewGuid().ToString("N");
        var a = await ConnectedShopAsync(seller);
        var b = await ConnectedShopAsync(seller);
        var orderA = await OrderAsync(a.Owner);
        var orderB = await OrderAsync(b.Owner);
        var chargeA = await ChargeAsync(a.Owner, orderA);
        await ChargeAsync(b.Owner, orderB);

        Mp.Pay(chargeA);
        (await fixture.Factory.CreateClient().SendAsync(FakeMercadoPago.Webhook(Mp.OrderOf(chargeA)))).StatusCode.ShouldBe(HttpStatusCode.OK);
        await ShouldBePaidOnce(a.Owner, orderA);
        await ShouldBeUnpaid(b.Owner, orderB);
        (await b.Owner.GetAsync($"/api/v1/payments/charges/{chargeA}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task CA_PAY_29_acesso_perto_de_vencer_e_renovado_e_a_falha_aparece_para_o_lojista()
    {
        var seller = Guid.NewGuid().ToString("N");
        Mp.ExpiresIn[seller] = (long)TimeSpan.FromDays(10).TotalSeconds;
        var s = await ConnectedShopAsync(seller);

        Mp.Down[seller] = true;
        await RunRoutinesAsync(TimeSpan.Zero, s.Tenant);
        (await s.Owner.GetFromJsonAsync<JsonElement>(Account)).GetProperty("status").GetString().ShouldBe("NeedsAttention");

        Mp.Down.TryRemove(seller, out _);
        await RunRoutinesAsync(TimeSpan.Zero, s.Tenant);
        var account = await s.Owner.GetFromJsonAsync<JsonElement>(Account);
        account.GetProperty("status").GetString().ShouldBe("Connected");
        account.GetProperty("tokenExpiresAt").GetDateTimeOffset().ShouldBeGreaterThan(DateTimeOffset.UtcNow.AddDays(170));
        await ChargeAsync(s.Owner, await OrderAsync(s.Owner)); // o acesso novo funciona
    }

    [Fact]
    public async Task RN_PAY_20_pix_real_exige_email()
    {
        var s = await ConnectedShopAsync();
        (await PixAsync(s.Owner, await OrderAsync(s.Owner), null)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }
}
