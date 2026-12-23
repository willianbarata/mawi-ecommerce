using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Mawi.Api.IntegrationTests.Infrastructure;
using Mawi.Application.Abstractions;
using Mawi.Infrastructure.Jobs;
using Mawi.Modules.Ecommerce.Infrastructure;
using Mawi.Modules.Payments.Infrastructure;

namespace Mawi.Api.IntegrationTests.Modules;

/// <summary>Prazo de pagamento da loja virtual, rodando sozinho em cada empresa (SPEC-PAY-001).</summary>
[Collection(ApiCollection.Name)]
public sealed class CheckoutExpirationTests(ApiFixture fixture)
{
    private sealed record Store(Guid Tenant, HttpClient Owner, HttpClient Public, Guid StorefrontId, Guid ItemId);

    private async Task<Store> NewStoreAsync()
    {
        var tenant = Guid.CreateVersion7();
        var owner = fixture.Factory.ClientFor(tenant, "*");
        var domain = $"loja-prazo-{Guid.NewGuid():N}.mawi.test";
        var sf = await owner.PutAsJsonAsync("/api/v1/storefront", new { name = "Prazo", type = "Ecommerce", primaryDomain = domain, whatsAppNumber = "5511912345678" });
        sf.EnsureSuccessStatusCode();
        var storefrontId = (await sf.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        (await owner.PostAsync("/api/v1/storefront/publish", null)).EnsureSuccessStatusCode();
        var item = await owner.PostAsJsonAsync("/api/v1/catalog/items", new { name = "Sapato", type = "Product", unit = "UN", price = 100m, trackStock = false, channels = new[] { "ecommerce" } });
        item.EnsureSuccessStatusCode();
        var pub = fixture.Factory.CreateClient();
        pub.DefaultRequestHeaders.Host = domain;
        return new Store(tenant, owner, pub, storefrontId, await item.Content.ReadFromJsonAsync<Guid>());
    }

    private static async Task SaveConfigAsync(Store s, bool allowPix, decimal discount)
    {
        var r = await s.Owner.PutAsJsonAsync("/api/v1/payments/channels/Storefront", new
        {
            allowPix, pixDiscountPercent = discount, allowCreditCard = false, maxInstallments = 1, maxInstallmentsWithoutInterest = 1, monthlyInterestRate = 0m, minInstallmentAmount = 5m,
            allowBoleto = false, boletoDiscountPercent = 0m, boletoDueDays = 3, allowCash = false, allowStoreCredit = false, allowCustomerCredit = false, maxCreditInstallments = 1, isActive = true,
        });
        r.IsSuccessStatusCode.ShouldBeTrue(await r.Content.ReadAsStringAsync());
    }

    private static async Task<(Guid Session, Guid Order)> CheckoutAsync(Store s, string method)
    {
        var r = await PostCheckoutAsync(s, method);
        r.StatusCode.ShouldBe(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
        var json = await r.Content.ReadFromJsonAsync<JsonElement>();
        return (json.GetProperty("sessionId").GetGuid(), json.GetProperty("orderId").GetGuid());
    }

    private static async Task<HttpResponseMessage> PostCheckoutAsync(Store s, string method, string? email = "ana@teste.com")
    {
        var token = $"sess-{Guid.NewGuid():N}";
        (await s.Public.PostAsJsonAsync("/api/v1/public/ecommerce/cart/items", new { storefrontId = s.StorefrontId, sessionToken = token, itemId = s.ItemId, quantity = 1m })).EnsureSuccessStatusCode();
        return await s.Public.PostAsJsonAsync("/api/v1/public/ecommerce/checkout", new
        {
            storefrontId = s.StorefrontId,
            sessionToken = token,
            customer = new { name = "Ana", email, phone = "11911112222", document = (string?)null },
            address = new { postalCode = "01001-000", street = "Rua A", number = "1", complement = (string?)null, neighborhood = "Sé", city = "São Paulo", state = "SP" },
            shippingRuleId = Guid.Empty,
            paymentMethod = method,
            idempotencyKey = $"idemp-{Guid.NewGuid():N}",
        });
    }

    private async Task SetExpirationAsync(Store s, DateTimeOffset at)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantContextSetter>().SetTenant(s.Tenant);
        (await scope.ServiceProvider.GetRequiredService<EcommerceDbContext>().CheckoutSessions.ExecuteUpdateAsync(x => x.SetProperty(c => c.ExpiresAt, at))).ShouldBeGreaterThan(0);
    }

    /// <summary>Volta o prazo da compra e roda as rotinas da empresa, como faz o Worker.</summary>
    private async Task RunRoutinesAfterAsync(Store s, TimeSpan overdue)
    {
        await SetExpirationAsync(s, DateTimeOffset.UtcNow - overdue);

        var runner = new TenantRoutinesBackgroundService(fixture.Factory.Services.GetRequiredService<IServiceScopeFactory>(), NullLogger<TenantRoutinesBackgroundService>.Instance);
        await runner.RunForTenantsAsync([s.Tenant], CancellationToken.None, force: true);
    }

    private static async Task<string> OrderStatus(Store s, Guid order) =>
        (await s.Owner.GetFromJsonAsync<JsonElement>($"/api/v1/sales/orders/{order}")).GetProperty("status").GetString()!;

    private static async Task<string> SessionStatus(Store s, Guid session) =>
        (await s.Public.GetFromJsonAsync<JsonElement>($"/api/v1/public/ecommerce/checkout/{session}")).GetProperty("status").GetString()!;

    [Fact]
    public async Task CA_PAY_14_pix_nao_pago_cancela_o_pedido_sozinho_depois_da_folga()
    {
        var s = await NewStoreAsync();
        var (session, order) = await CheckoutAsync(s, "pix");

        await RunRoutinesAfterAsync(s, TimeSpan.FromMinutes(2)); // dentro da folga de 5 minutos
        (await OrderStatus(s, order)).ShouldBe("Placed");

        await RunRoutinesAfterAsync(s, TimeSpan.FromMinutes(6));
        (await OrderStatus(s, order)).ShouldBe("Canceled");
        (await SessionStatus(s, session)).ShouldBe("Canceled");
    }

    [Fact]
    public async Task CA_PAY_14_pedido_combinado_pelo_whatsapp_nunca_vence()
    {
        var s = await NewStoreAsync();
        var (_, order) = await CheckoutAsync(s, "whatsapp");

        await RunRoutinesAfterAsync(s, TimeSpan.FromDays(3));
        (await OrderStatus(s, order)).ShouldBe("Placed");
    }

    [Fact]
    public async Task CA_PAY_14_pedido_pago_no_balcao_ou_aceito_pela_loja_nao_e_cancelado()
    {
        var s = await NewStoreAsync();
        var (paidSession, paidOrder) = await CheckoutAsync(s, "pix");
        var total = (await s.Owner.GetFromJsonAsync<JsonElement>($"/api/v1/sales/orders/{paidOrder}")).GetProperty("total").GetDecimal();
        (await s.Owner.PostAsJsonAsync($"/api/v1/sales/orders/{paidOrder}/payments", new { method = "Cash", amount = total })).EnsureSuccessStatusCode();

        await RunRoutinesAfterAsync(s, TimeSpan.FromHours(1));
        (await OrderStatus(s, paidOrder)).ShouldNotBe("Canceled");
        (await SessionStatus(s, paidSession)).ShouldBe("Completed");
    }

    [Fact]
    public async Task CA_PAY_17_desconto_no_pix_vale_so_nos_produtos_e_so_depois_de_salvo()
    {
        var s = await NewStoreAsync();
        (await s.Public.GetFromJsonAsync<JsonElement>("/api/v1/public/ecommerce/payment-options")).GetProperty("pixDiscountPercent").GetDecimal().ShouldBe(0m);
        await SaveConfigAsync(s, allowPix: true, discount: 5m);
        (await s.Public.GetFromJsonAsync<JsonElement>("/api/v1/public/ecommerce/payment-options")).GetProperty("pixDiscountPercent").GetDecimal().ShouldBe(5m);

        var token = $"sess-{Guid.NewGuid():N}";
        (await s.Public.PostAsJsonAsync("/api/v1/public/ecommerce/cart/items", new { storefrontId = s.StorefrontId, sessionToken = token, itemId = s.ItemId, quantity = 1m })).EnsureSuccessStatusCode();
        async Task<decimal> Total(string method) => (await (await s.Public.PostAsJsonAsync("/api/v1/public/ecommerce/checkout/preview", new { storefrontId = s.StorefrontId, sessionToken = token, postalCode = "01001-000", shippingRuleId = Guid.Empty, paymentMethod = method })).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("total").GetDecimal();
        (await Total("pix")).ShouldBe(115m);
        (await Total("whatsapp")).ShouldBe(120m);

        var (_, order) = await CheckoutAsync(s, "pix");
        (await s.Owner.GetFromJsonAsync<JsonElement>($"/api/v1/sales/orders/{order}")).GetProperty("total").GetDecimal().ShouldBe(115m);
    }

    [Fact]
    public async Task CA_PAY_05_sem_conta_ou_com_pix_desligado_a_loja_nao_oferece_e_a_api_recusa()
    {
        var s = await NewStoreAsync();
        async Task ShouldNotOfferPix()
        {
            (await s.Public.GetFromJsonAsync<JsonElement>("/api/v1/public/ecommerce/payment-options")).GetProperty("pix").GetBoolean().ShouldBeFalse();
            (await PostCheckoutAsync(s, "pix")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
            await CheckoutAsync(s, "whatsapp");
        }

        var simulated = fixture.Factory.Services.GetRequiredService<IOptions<SimulatedGatewayOptions>>().Value;
        var before = simulated.Enabled;
        simulated.Enabled = false; // como em produção, sem Mercado Pago conectado
        try
        {
            await ShouldNotOfferPix();
        }
        finally
        {
            simulated.Enabled = before;
        }

        await SaveConfigAsync(s, allowPix: false, discount: 0m);
        await ShouldNotOfferPix();
    }

    [Fact]
    public async Task CA_PAY_28_novo_pix_no_mesmo_pedido_ate_o_prazo_terminar()
    {
        var s = await NewStoreAsync();
        (await PostCheckoutAsync(s, "pix", email: null)).StatusCode.ShouldBe(HttpStatusCode.BadRequest); // RN-PAY-20

        var (session, order) = await CheckoutAsync(s, "pix");
        var url = $"/api/v1/public/ecommerce/checkout/{session}";
        async Task<string?> Code() => (await s.Public.GetFromJsonAsync<JsonElement>(url)).GetProperty("pixCopyPaste").GetString();
        var first = await Code();

        async Task SetChargeExpirationAsync(DateTimeOffset at)
        {
            await using var scope = fixture.Factory.Services.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<ITenantContextSetter>().SetTenant(s.Tenant);
            await scope.ServiceProvider.GetRequiredService<PaymentsDbContext>().Charges.ExecuteUpdateAsync(x => x.SetProperty(c => c.ExpiresAt, at));
        }

        // Código ainda válido: devolve o mesmo, com o prazo que resta ao código (e não 30 minutos novos).
        await SetChargeExpirationAsync(DateTimeOffset.UtcNow.AddMinutes(10));
        var reused = await s.Public.PostAsync($"{url}/payments", null);
        reused.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await reused.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("expiresAt").GetDateTimeOffset().ShouldBeLessThan(DateTimeOffset.UtcNow.AddMinutes(11));
        (await Code()).ShouldBe(first);

        // Venceu há um minuto: código novo, mesmo pedido, novo prazo.
        await SetExpirationAsync(s, DateTimeOffset.UtcNow.AddMinutes(-1));
        await SetChargeExpirationAsync(DateTimeOffset.UtcNow.AddMinutes(-1));

        var retried = await s.Public.PostAsync($"{url}/payments", null);
        retried.StatusCode.ShouldBe(HttpStatusCode.OK, await retried.Content.ReadAsStringAsync());
        var status = await retried.Content.ReadFromJsonAsync<JsonElement>();
        status.GetProperty("orderId").GetGuid().ShouldBe(order);
        status.GetProperty("pixCopyPaste").GetString().ShouldNotBe(first);
        status.GetProperty("expiresAt").GetDateTimeOffset().ShouldBeGreaterThan(DateTimeOffset.UtcNow.AddMinutes(28));

        await SetExpirationAsync(s, DateTimeOffset.UtcNow.AddMinutes(-4));
        (await s.Public.PostAsync($"{url}/payments", null)).StatusCode.ShouldBe(HttpStatusCode.Conflict);

        // Outra loja não alcança a compra.
        var other = await NewStoreAsync();
        (await other.Public.PostAsync($"{url}/payments", null)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData("Production", "true", false)]
    [InlineData("Production", null, true)]
    [InlineData("Development", "true", true)]
    public void CA_PAY_06_pix_simulado_em_producao_impede_a_aplicacao_de_iniciar(string environment, string? enabled, bool starts)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IHostEnvironment>(new HostingEnvironment { EnvironmentName = environment });
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Payments:Simulated:Enabled"] = enabled, ["Outbox:Enabled"] = "false" }).Build();
        new PaymentsModule().Register(services, configuration);
        using var provider = services.BuildServiceProvider();

        // É o que o host executa antes de aceitar a primeira requisição.
        var validate = () => provider.GetRequiredService<IStartupValidator>().Validate();
        if (starts)
        {
            validate.ShouldNotThrow();
        }
        else
        {
            validate.ShouldThrow<OptionsValidationException>().Message.ShouldContain("não recebe dinheiro");
        }
    }
}
