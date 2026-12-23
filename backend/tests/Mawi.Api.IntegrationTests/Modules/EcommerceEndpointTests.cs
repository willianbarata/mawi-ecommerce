using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Mawi.Api.IntegrationTests.Infrastructure;
using Mawi.Modules.Ecommerce.Contracts;
using Mawi.Modules.Ecommerce.Infrastructure;
using Mawi.Testing;
using Shouldly;
using Xunit;

namespace Mawi.Api.IntegrationTests.Modules;

[Collection(ApiCollection.Name)]
public sealed class EcommerceEndpointTests(ApiFixture fixture)
{
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);

    /// <summary>Código de login lido da mensagem enfileirada para o comprador (WhatsApp/e-mail).</summary>
    private async Task<string> LastLoginCodeAsync(Guid tenantId, string recipient)
    {
        using var scope = fixture.Factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<Mawi.Application.Abstractions.ITenantContextSetter>().SetTenant(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<Mawi.Modules.Notifications.Infrastructure.NotificationsDbContext>();
        var bodies = await db.Messages.Where(m => m.Recipient == recipient && m.Subject == "Seu código de acesso").Select(m => new { m.Id, m.Body }).ToListAsync();
        var body = bodies.OrderByDescending(m => m.Id.ToString("N"), StringComparer.Ordinal).First().Body;
        return System.Text.RegularExpressions.Regex.Match(body, @"\b\d{6}\b").Value;
    }

    [Fact]
    public async Task Ecommerce_fluxo_completo_carrinho_frete_login_sem_senha_e_checkout()
    {
        var tenantId = Guid.CreateVersion7();
        var client = fixture.Factory.ClientFor(tenantId, "*");
        var publicClient = fixture.Factory.CreateClient();

        var primaryDomain = $"loja-{Guid.NewGuid():N}.mawi.test";

        // 1. Setup de Loja
        var sfReq = new
        {
            name = "E-Commerce Alpha",
            type = "Ecommerce",
            primaryDomain = primaryDomain,
            whatsAppNumber = "5511912345678"
        };
        var sfRes = await client.PutAsJsonAsync("/api/v1/storefront", sfReq);
        sfRes.StatusCode.ShouldBe(HttpStatusCode.OK);
        var sfJson = await sfRes.Content.ReadFromJsonAsync<JsonElement>();
        var storefrontId = Guid.Parse(sfJson.GetProperty("id").GetString()!);

        // Publicar loja para que o HostResolver mapeie o domínio para o tenant
        var pubRes = await client.PostAsync("/api/v1/storefront/publish", null);
        pubRes.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        publicClient.DefaultRequestHeaders.Host = primaryDomain;

        // 2. Setup de Item no Catálogo
        var itemReq = new
        {
            name = "Camiseta Masculina Algodão",
            sku = "CAM-ALG-001",
            type = "Product",
            unit = "UN",
            price = 100.00m,
            trackStock = true
        };
        var itemRes = await client.PostAsJsonAsync("/api/v1/catalog/items", itemReq);
        itemRes.StatusCode.ShouldBe(HttpStatusCode.Created);
        var itemId = await itemRes.Content.ReadFromJsonAsync<Guid>();

        // 3. Cadastrar Regras de Frete no Backoffice (F4-BE-05)
        var rule1Req = new
        {
            storefrontId = storefrontId,
            name = "Sedex Expresso",
            type = "PostalCodeRange",
            price = 25.00m,
            estimatedDays = 2,
            startPostalCode = "01000-000",
            endPostalCode = "09999-999"
        };
        var rule1Res = await client.PostAsJsonAsync("/api/v1/ecommerce/shipping/rules", rule1Req);
        rule1Res.StatusCode.ShouldBe(HttpStatusCode.OK);
        var sedexRuleId = Guid.Parse((await rule1Res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetString()!);

        // Regra Frete Grátis acima de R$ 199 (CA-ECO-03)
        var ruleFreeReq = new
        {
            storefrontId = storefrontId,
            name = "Frete Grátis Especial",
            type = "FreeAboveAmount",
            price = 0m,
            estimatedDays = 5,
            minOrderAmount = 199.00m
        };
        var ruleFreeRes = await client.PostAsJsonAsync("/api/v1/ecommerce/shipping/rules", ruleFreeReq);
        ruleFreeRes.StatusCode.ShouldBe(HttpStatusCode.OK);
        var freeRuleId = Guid.Parse((await ruleFreeRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetString()!);

        // Cupom real cadastrado em Vendas (o carrinho valida pelas regras do cupom).
        (await client.PostAsJsonAsync("/api/v1/sales/coupons", new { code = "PROMO10", kind = "Percent", value = 10m, isActive = true, channels = Array.Empty<string>() })).EnsureSuccessStatusCode();

        // 4. Cotação de Frete Pública (F4-BE-05 & CA-ECO-03)
        // Subtotal de R$ 100 -> Apenas Sedex (R$ 25.00)
        var quoteReq1 = new
        {
            storefrontId = storefrontId,
            postalCode = "01001-000",
            cartSubtotal = 100.00m
        };
        var quoteRes1 = await publicClient.PostAsJsonAsync("/api/v1/public/ecommerce/shipping/quote", quoteReq1);
        quoteRes1.StatusCode.ShouldBe(HttpStatusCode.OK);
        var quotes1 = await quoteRes1.Content.ReadFromJsonAsync<List<ShippingQuoteDto>>(JsonOpts);
        quotes1.ShouldNotBeNull();
        quotes1.Any(q => q.Name == "Sedex Expresso" && q.Price == 25.00m).ShouldBeTrue();
        quotes1.Any(q => q.IsFree).ShouldBeFalse();

        // Subtotal de R$ 210 -> CA-ECO-03: deve conter a opção Grátis (R$ 0.00)
        var quoteReq2 = new
        {
            storefrontId = storefrontId,
            postalCode = "01001-000",
            cartSubtotal = 210.00m
        };
        var quoteRes2 = await publicClient.PostAsJsonAsync("/api/v1/public/ecommerce/shipping/quote", quoteReq2);
        quoteRes2.StatusCode.ShouldBe(HttpStatusCode.OK);
        var quotes2 = await quoteRes2.Content.ReadFromJsonAsync<List<ShippingQuoteDto>>(JsonOpts);
        quotes2.ShouldNotBeNull();
        quotes2.Any(q => q.IsFree && q.Price == 0m).ShouldBeTrue();

        // 5. Carrinho Anônimo (F4-BE-03)
        var sessionToken = $"sess-{Guid.NewGuid():N}";

        // Obter / criar carrinho
        var cartRes = await publicClient.GetAsync($"/api/v1/public/ecommerce/cart?storefrontId={storefrontId}&sessionToken={sessionToken}");
        cartRes.StatusCode.ShouldBe(HttpStatusCode.OK);
        var cart = await cartRes.Content.ReadFromJsonAsync<CartDto>(JsonOpts);
        cart.ShouldNotBeNull();
        cart.Items.ShouldBeEmpty();

        // Adicionar item
        var addItemReq = new
        {
            storefrontId = storefrontId,
            sessionToken = sessionToken,
            itemId = itemId,
            quantity = 2m
        };
        var addItemRes = await publicClient.PostAsJsonAsync("/api/v1/public/ecommerce/cart/items", addItemReq);
        addItemRes.StatusCode.ShouldBe(HttpStatusCode.OK);
        cart = await addItemRes.Content.ReadFromJsonAsync<CartDto>(JsonOpts);
        cart!.Items.Count.ShouldBe(1);
        cart.Subtotal.ShouldBe(200.00m); // 2 * 100

        // Cupom inexistente é recusado (antes qualquer código dava desconto).
        var fakeCoupon = await publicClient.PostAsJsonAsync("/api/v1/public/ecommerce/cart/coupon", new { storefrontId, sessionToken, couponCode = "INVENTADO10" });
        fakeCoupon.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        // Aplicar cupom
        var couponReq = new
        {
            storefrontId = storefrontId,
            sessionToken = sessionToken,
            couponCode = "PROMO10"
        };
        var couponRes = await publicClient.PostAsJsonAsync("/api/v1/public/ecommerce/cart/coupon", couponReq);
        couponRes.StatusCode.ShouldBe(HttpStatusCode.OK);
        cart = await couponRes.Content.ReadFromJsonAsync<CartDto>(JsonOpts);
        cart!.CouponDiscount.ShouldBe(20.00m); // 10% de 200

        // Definir frete
        var shippingReq = new
        {
            storefrontId = storefrontId,
            sessionToken = sessionToken,
            postalCode = "01001-000",
            shippingRuleId = freeRuleId
        };

        // Frete é a regra cadastrada: id inventado não vale (antes o valor vinha do navegador).
        var fakeShipping = await publicClient.PostAsJsonAsync("/api/v1/public/ecommerce/cart/shipping", new { storefrontId, sessionToken, postalCode = "01001-000", shippingRuleId = Guid.NewGuid() });
        fakeShipping.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var shippingRes = await publicClient.PostAsJsonAsync("/api/v1/public/ecommerce/cart/shipping", shippingReq);
        shippingRes.StatusCode.ShouldBe(HttpStatusCode.OK);
        cart = await shippingRes.Content.ReadFromJsonAsync<CartDto>(JsonOpts);
        cart!.Total.ShouldBe(180.00m); // 200 - 20 + 0

        // Resumo do checkout calculado no servidor.
        var previewRes = await publicClient.PostAsJsonAsync("/api/v1/public/ecommerce/checkout/preview", new { storefrontId, sessionToken, postalCode = "01001-000", shippingRuleId = freeRuleId });
        previewRes.StatusCode.ShouldBe(HttpStatusCode.OK);
        var preview = await previewRes.Content.ReadFromJsonAsync<CheckoutPreviewDto>(JsonOpts);
        preview!.ItemsTotal.ShouldBe(200m);
        preview.CouponCode.ShouldBe("PROMO10");
        preview.CouponDiscount.ShouldBe(20m);
        preview.ShippingOptions.Select(o => o.RuleId).ShouldContain(sedexRuleId);
        preview.Total.ShouldBe(180m);

        // 6. Autenticação sem senha do comprador (F4-BE-04)
        var buyerEmail = "comprador@teste.com";
        var sendCodeReq = new
        {
            storefrontId = storefrontId,
            recipient = buyerEmail,
            channel = "Email"
        };
        var sendCodeRes = await publicClient.PostAsJsonAsync("/api/v1/public/ecommerce/auth/send-code", sendCodeReq);
        sendCodeRes.StatusCode.ShouldBe(HttpStatusCode.OK);

        // O código só existe na mensagem enviada ao comprador (no banco fica apenas o hash).
        var generatedCode = await LastLoginCodeAsync(tenantId, buyerEmail);

        // Verificar código e vincular carrinho
        var verifyCodeReq = new
        {
            storefrontId = storefrontId,
            recipient = buyerEmail,
            code = generatedCode,
            sessionToken = sessionToken
        };
        var verifyCodeRes = await publicClient.PostAsJsonAsync("/api/v1/public/ecommerce/auth/verify-code", verifyCodeReq);
        verifyCodeRes.StatusCode.ShouldBe(HttpStatusCode.OK);
        var authDto = await verifyCodeRes.Content.ReadFromJsonAsync<BuyerAuthDto>(JsonOpts);
        authDto.ShouldNotBeNull();
        authDto.CustomerId.ShouldNotBe(Guid.Empty);
        authDto.Token.ShouldNotBeNullOrWhiteSpace();

        // 7. Checkout com Pix (CA-ECO-01 & RN-ECO-01)
        var idempotencyKey = $"idemp-{Guid.NewGuid():N}";
        var checkoutReq = new
        {
            storefrontId = storefrontId,
            sessionToken = sessionToken,
            customer = new
            {
                name = "Carlos Comprador",
                email = buyerEmail,
                phone = "11988887777",
                document = "12345678909"
            },
            address = new
            {
                postalCode = "01001-000",
                street = "Praça da Sé",
                number = "100",
                complement = "Apto 12",
                neighborhood = "Sé",
                city = "São Paulo",
                state = "SP"
            },
            shippingRuleId = freeRuleId,
            paymentMethod = "pix",
            idempotencyKey = idempotencyKey,
            storefrontMode = "Ecommerce"
        };

        var checkoutRes = await publicClient.PostAsJsonAsync("/api/v1/public/ecommerce/checkout", checkoutReq);
        checkoutRes.StatusCode.ShouldBe(HttpStatusCode.OK);
        var checkoutResult = await checkoutRes.Content.ReadFromJsonAsync<CheckoutResultDto>(JsonOpts);
        checkoutResult.ShouldNotBeNull();
        checkoutResult.OrderId.ShouldNotBeNull();
        checkoutResult.OrderNumber.ShouldNotBeNull();
        checkoutResult.TotalAmount.ShouldBe(180.00m);
        checkoutResult.Status.ShouldBe("Processing");
        checkoutResult.PixCopyPaste.ShouldNotBeNullOrWhiteSpace();

        // Página de obrigado: andamento sem dados pessoais do comprador.
        var statusJson = await publicClient.GetStringAsync($"/api/v1/public/ecommerce/checkout/{checkoutResult.SessionId}");
        statusJson.ShouldContain("pixCopyPaste");
        statusJson.ShouldNotContain("Carlos");
        statusJson.ShouldNotContain("11988887777");

        // Testar idempotência (repetir com a mesma idempotencyKey retorna o mesmo resultado)
        var repeatRes = await publicClient.PostAsJsonAsync("/api/v1/public/ecommerce/checkout", checkoutReq);
        repeatRes.StatusCode.ShouldBe(HttpStatusCode.OK);
        var repeatResult = await repeatRes.Content.ReadFromJsonAsync<CheckoutResultDto>(JsonOpts);
        repeatResult!.SessionId.ShouldBe(checkoutResult.SessionId);
        repeatResult.OrderId.ShouldBe(checkoutResult.OrderId);

        // 8. Consulta de pedidos na conta do comprador (F4-BE-04)
        var accountClient = fixture.Factory.CreateClient();
        accountClient.DefaultRequestHeaders.Host = primaryDomain;
        accountClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", authDto.Token);

        var ordersRes = await accountClient.GetAsync("/api/v1/public/ecommerce/account/orders");
        ordersRes.StatusCode.ShouldBe(HttpStatusCode.OK);
        var orders = await ordersRes.Content.ReadFromJsonAsync<List<BuyerOrderDto>>(JsonOpts);
        orders.ShouldNotBeNull();
        orders.Any(o => o.Id == checkoutResult.OrderId).ShouldBeTrue();

        // 9. Modo WhatsAppCatalog (CA-ECO-06)
        var waSessionToken = $"sess-wa-{Guid.NewGuid():N}";
        await publicClient.PostAsJsonAsync("/api/v1/public/ecommerce/cart/items", new
        {
            storefrontId = storefrontId,
            sessionToken = waSessionToken,
            itemId = itemId,
            quantity = 1m
        });

        var waCheckoutReq = new
        {
            storefrontId = storefrontId,
            sessionToken = waSessionToken,
            customer = new
            {
                name = "Mariana WhatsApp",
                email = "mariana@teste.com",
                phone = "5511977776666",
                document = "98765432100"
            },
            address = new
            {
                postalCode = "01001-000",
                street = "Rua Direita",
                number = "50",
                complement = (string?)null,
                neighborhood = "Centro",
                city = "São Paulo",
                state = "SP"
            },
            shippingRuleId = sedexRuleId,
            paymentMethod = "whatsapp",
            idempotencyKey = $"idemp-wa-{Guid.NewGuid():N}",
            storefrontMode = "WhatsAppCatalog"
        };

        var waRes = await publicClient.PostAsJsonAsync("/api/v1/public/ecommerce/checkout", waCheckoutReq);
        waRes.StatusCode.ShouldBe(HttpStatusCode.OK);
        var waResult = await waRes.Content.ReadFromJsonAsync<CheckoutResultDto>(JsonOpts);
        waResult.ShouldNotBeNull();
        waResult.WhatsAppUrl.ShouldNotBeNull();
        // A conversa abre com o WhatsApp da LOJA (antes abria com o próprio comprador).
        waResult.WhatsAppUrl.ShouldStartWith("https://wa.me/5511912345678?text=");
        waResult.WhatsAppUrl.ShouldContain("Pedido");
        waResult.TotalAmount.ShouldBe(125m); // 100 + Sedex 25
    }

    [Fact]
    public async Task CA_ECO_02_checkout_recalcula_promocao_no_servidor_e_ignora_valores_do_navegador()
    {
        var client = fixture.Factory.ClientFor(Guid.CreateVersion7(), "*");
        var domain = $"loja-promo-{Guid.NewGuid():N}.mawi.test";
        var sf = await client.PutAsJsonAsync("/api/v1/storefront", new { name = "Promo", type = "Ecommerce", primaryDomain = domain });
        var storefrontId = Guid.Parse((await sf.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetString()!);
        await client.PostAsync("/api/v1/storefront/publish", null);
        var item = await (await client.PostAsJsonAsync("/api/v1/catalog/items", new { name = "Meia", type = "Product", unit = "UN", price = 100m, trackStock = false, channels = new[] { "ecommerce" } })).Content.ReadFromJsonAsync<Guid>();
        (await client.PostAsJsonAsync("/api/v1/catalog/promotions", new { name = "Leve 3 pague 2", kind = "BuyXPayY", buyQuantity = 3, payQuantity = 2, itemIds = new[] { item }, categoryIds = Array.Empty<Guid>(), channels = Array.Empty<string>(), daysOfWeek = Array.Empty<int>(), isActive = true })).EnsureSuccessStatusCode();

        var pub = fixture.Factory.CreateClient();
        pub.DefaultRequestHeaders.Host = domain;
        var session = $"sess-{Guid.NewGuid():N}";
        (await pub.PostAsJsonAsync("/api/v1/public/ecommerce/cart/items", new { storefrontId, sessionToken = session, itemId = item, quantity = 3m })).EnsureSuccessStatusCode();

        var previewRes = await pub.PostAsJsonAsync("/api/v1/public/ecommerce/checkout/preview", new { storefrontId, sessionToken = session, postalCode = "01001-000", shippingRuleId = Guid.Empty });
        previewRes.StatusCode.ShouldBe(HttpStatusCode.OK, await previewRes.Content.ReadAsStringAsync());
        var preview = (await previewRes.Content.ReadFromJsonAsync<CheckoutPreviewDto>(JsonOpts))!;
        preview.ItemsTotal.ShouldBe(200m);
        preview.Lines.ShouldHaveSingleItem().PromotionName.ShouldBe("Leve 3 pague 2");
        preview.Total.ShouldBe(220m); // + entrega padrão 20

        // Campos antigos (valor do frete/desconto) enviados pelo navegador não têm efeito.
        var res = await pub.PostAsJsonAsync("/api/v1/public/ecommerce/checkout", new
        {
            storefrontId,
            sessionToken = session,
            customer = new { name = "Ana", email = "ana@teste.com", phone = "11911112222", document = (string?)null },
            address = new { postalCode = "01001-000", street = "Rua A", number = "1", complement = (string?)null, neighborhood = "Sé", city = "São Paulo", state = "SP" },
            shippingRuleId = Guid.Empty,
            shippingAmount = 0m,
            couponDiscount = 500m,
            paymentMethod = "pix",
            idempotencyKey = $"idemp-{Guid.NewGuid():N}",
        });
        res.StatusCode.ShouldBe(HttpStatusCode.OK, await res.Content.ReadAsStringAsync());
        var result = (await res.Content.ReadFromJsonAsync<CheckoutResultDto>(JsonOpts))!;
        result.TotalAmount.ShouldBe(220m);

        var order = await client.GetFromJsonAsync<JsonElement>($"/api/v1/sales/orders/{result.OrderId}");
        order.GetProperty("total").GetDecimal().ShouldBe(220m);

        // Cupom inventado no checkout é recusado.
        (await pub.PostAsJsonAsync("/api/v1/public/ecommerce/cart/items", new { storefrontId, sessionToken = session, itemId = item, quantity = 1m })).EnsureSuccessStatusCode();
        var bad = await pub.PostAsJsonAsync("/api/v1/public/ecommerce/checkout", new
        {
            storefrontId,
            sessionToken = session,
            customer = new { name = "Ana", email = "ana@teste.com", phone = "11911112222", document = (string?)null },
            address = new { postalCode = "01001-000", street = "Rua A", number = "1", complement = (string?)null, neighborhood = "Sé", city = "São Paulo", state = "SP" },
            shippingRuleId = Guid.Empty,
            couponCode = "QUALQUER20",
            paymentMethod = "pix",
            idempotencyKey = $"idemp-{Guid.NewGuid():N}",
        });
        bad.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task F4_BE_04_codigo_de_login_so_em_hash_com_limite_de_tentativas_e_de_envios()
    {
        var tenantId = Guid.CreateVersion7();
        var client = fixture.Factory.ClientFor(tenantId, "*");
        var domain = $"loja-login-{Guid.NewGuid():N}.mawi.test";
        var sf = await client.PutAsJsonAsync("/api/v1/storefront", new { name = "Login", type = "Ecommerce", primaryDomain = domain });
        var storefrontId = Guid.Parse((await sf.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetString()!);
        await client.PostAsync("/api/v1/storefront/publish", null);
        var pub = fixture.Factory.CreateClient();
        pub.DefaultRequestHeaders.Host = domain;

        Task<HttpResponseMessage> Send(string recipient) => pub.PostAsJsonAsync("/api/v1/public/ecommerce/auth/send-code", new { storefrontId, recipient, channel = "WhatsApp" });
        Task<HttpResponseMessage> Verify(string recipient, string code) => pub.PostAsJsonAsync("/api/v1/public/ecommerce/auth/verify-code", new { storefrontId, recipient, code });

        (await Send("abc")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        // Telefone com ou sem máscara é o mesmo destino.
        (await Send("(11) 98888-7777")).StatusCode.ShouldBe(HttpStatusCode.OK);
        var code = await LastLoginCodeAsync(tenantId, "11988887777");
        code.Length.ShouldBe(6);

        using (var scope = fixture.Factory.Services.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<Mawi.Application.Abstractions.ITenantContextSetter>().SetTenant(tenantId);
            var db = scope.ServiceProvider.GetRequiredService<EcommerceDbContext>();
            var row = await db.CustomerLoginCodes.SingleAsync(c => c.StorefrontId == storefrontId);
            row.CodeHash.Length.ShouldBe(64);
            row.CodeHash.ShouldNotContain(code);
            var raw = await db.Database.SqlQueryRaw<string>("SELECT code_hash AS \"Value\" FROM ecommerce.customer_login_codes WHERE id = {0}", row.Id).SingleAsync();
            raw.ShouldNotBe(code);
        }

        // 5 tentativas erradas esgotam o código: nem o certo vale depois.
        var wrong = code == "000000" ? "111111" : "000000";
        for (var i = 0; i < 5; i++)
        {
            (await Verify("11988887777", wrong)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        }

        (await Verify("11988887777", code)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        // Novo código funciona uma única vez.
        (await Send("11988887777")).StatusCode.ShouldBe(HttpStatusCode.OK);
        var second = await LastLoginCodeAsync(tenantId, "11988887777");
        var ok = await Verify("11 98888 7777", second);
        ok.StatusCode.ShouldBe(HttpStatusCode.OK, await ok.Content.ReadAsStringAsync());
        (await Verify("11988887777", second)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        // No máximo 3 códigos por destino a cada 10 minutos.
        (await Send("11988887777")).StatusCode.ShouldBe(HttpStatusCode.OK);
        var blocked = await Send("11988887777");
        blocked.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await blocked.Content.ReadAsStringAsync()).ShouldContain("auth.too_many_codes");
    }

    [Fact]
    public async Task F4_BE_04_token_do_comprador_forjado_ou_de_outra_loja_nao_abre_a_conta()
    {
        var tenantA = Guid.CreateVersion7();
        var tenantB = Guid.CreateVersion7();
        var domainA = $"loja-a-{Guid.NewGuid():N}.mawi.test";
        var domainB = $"loja-b-{Guid.NewGuid():N}.mawi.test";
        Guid storeA = Guid.Empty;
        foreach (var (tenant, domain) in new[] { (tenantA, domainA), (tenantB, domainB) })
        {
            var admin = fixture.Factory.ClientFor(tenant, "*");
            var sf = await admin.PutAsJsonAsync("/api/v1/storefront", new { name = "Loja", type = "Ecommerce", primaryDomain = domain });
            var id = Guid.Parse((await sf.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetString()!);
            if (tenant == tenantA) storeA = id;
            await admin.PostAsync("/api/v1/storefront/publish", null);
        }

        var pubA = fixture.Factory.CreateClient();
        pubA.DefaultRequestHeaders.Host = domainA;
        (await pubA.PostAsJsonAsync("/api/v1/public/ecommerce/auth/send-code", new { storefrontId = storeA, recipient = "ana@teste.com", channel = "Email" })).EnsureSuccessStatusCode();
        var code = await LastLoginCodeAsync(tenantA, "ana@teste.com");
        var auth = (await (await pubA.PostAsJsonAsync("/api/v1/public/ecommerce/auth/verify-code", new { storefrontId = storeA, recipient = "ana@teste.com", code })).Content.ReadFromJsonAsync<BuyerAuthDto>(JsonOpts))!;

        async Task<HttpStatusCode> Orders(string host, string token)
        {
            var c = fixture.Factory.CreateClient();
            c.DefaultRequestHeaders.Host = host;
            c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return (await c.GetAsync("/api/v1/public/ecommerce/account/orders")).StatusCode;
        }

        (await Orders(domainA, auth.Token)).ShouldBe(HttpStatusCode.OK);
        // O mesmo token na loja de outra empresa não vale.
        (await Orders(domainB, auth.Token)).ShouldBe(HttpStatusCode.Unauthorized);

        // Token no formato antigo assinado com a chave que estava no código-fonte não vale mais.
        var payload = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes($"{tenantA:N}:{auth.CustomerId:N}:Ana::::{DateTimeOffset.UtcNow.AddDays(1).ToUnixTimeSeconds()}"));
        using var hmac = new System.Security.Cryptography.HMACSHA256(System.Text.Encoding.UTF8.GetBytes("MAWI-Ecommerce-BuyerTokenSecretKey-2026-Modular-HMAC!"));
        var forged = $"{payload}.{Convert.ToBase64String(hmac.ComputeHash(System.Text.Encoding.UTF8.GetBytes(payload)))}";
        (await Orders(domainA, forged)).ShouldBe(HttpStatusCode.Unauthorized);

        // Token adulterado (outro cliente na carga) não vale.
        var parts = auth.Token.Split('.');
        (await Orders(domainA, $"{parts[0]}x.{parts[1]}")).ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task CA_FOOD_01_02_complementos_no_carrinho_validados_e_precificados_no_servidor()
    {
        var client = fixture.Factory.ClientFor(Guid.CreateVersion7(), "*");
        var domain = $"loja-pizza-{Guid.NewGuid():N}.mawi.test";
        var sf = await client.PutAsJsonAsync("/api/v1/storefront", new { name = "Pizzaria", type = "Ecommerce", primaryDomain = domain });
        var storefrontId = Guid.Parse((await sf.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetString()!);
        await client.PostAsync("/api/v1/storefront/publish", null);

        async Task<Guid> Group(object body) => await (await client.PostAsJsonAsync("/api/v1/catalog/modifier-groups", body)).Content.ReadFromJsonAsync<Guid>();
        var massa = await Group(new { name = "Massa", min = 1, max = 1, allowRepeat = false, pricing = "Sum", options = new[] { new { id = Guid.Empty, name = "Tradicional", price = 0m, available = true }, new { id = Guid.Empty, name = "Integral", price = 5m, available = true } } });
        var borda = await Group(new { name = "Borda", min = 0, max = 1, allowRepeat = false, pricing = "Sum", options = new[] { new { id = Guid.Empty, name = "Catupiry", price = 8m, available = true } } });
        var adicionais = await Group(new { name = "Adicionais", min = 0, max = 3, allowRepeat = true, pricing = "Sum", options = new[] { new { id = Guid.Empty, name = "Bacon", price = 4m, available = true } } });
        var outro = await Group(new { name = "Molho", min = 0, max = 1, allowRepeat = false, pricing = "Sum", options = new[] { new { id = Guid.Empty, name = "Pesto", price = 3m, available = true } } });

        var groups = (await client.GetFromJsonAsync<List<JsonElement>>("/api/v1/catalog/modifier-groups"))!;
        Guid Opt(Guid group, string name) => Guid.Parse(groups.Single(g => g.GetProperty("id").GetGuid() == group).GetProperty("options").EnumerateArray().Single(o => o.GetProperty("name").GetString() == name).GetProperty("id").GetString()!);
        var tradicional = Opt(massa, "Tradicional");
        var integral = Opt(massa, "Integral");
        var catupiry = Opt(borda, "Catupiry");
        var bacon = Opt(adicionais, "Bacon");
        var pesto = Opt(outro, "Pesto");

        var pizza = await (await client.PostAsJsonAsync("/api/v1/catalog/items", new { name = "Pizza Calabresa", type = "Product", unit = "UN", price = 40m, trackStock = false, channels = new[] { "ecommerce" }, modifierGroupIds = new[] { massa, borda, adicionais } })).Content.ReadFromJsonAsync<Guid>();

        var pub = fixture.Factory.CreateClient();
        pub.DefaultRequestHeaders.Host = domain;
        var session = $"sess-{Guid.NewGuid():N}";
        Task<HttpResponseMessage> Add(object[] modifiers, decimal qty = 1m) =>
            pub.PostAsJsonAsync("/api/v1/public/ecommerce/cart/items", new { storefrontId, sessionToken = session, itemId = pizza, quantity = qty, modifiers });

        // Grupo obrigatório (massa) sem escolha não entra no carrinho.
        (await Add([])).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        // Mais adicionais que o máximo, opção de grupo que não é do produto, opção inventada e duas massas são recusados.
        (await Add([new { groupId = massa, optionId = tradicional, quantity = 1 }, new { groupId = adicionais, optionId = bacon, quantity = 4 }])).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Add([new { groupId = massa, optionId = tradicional, quantity = 1 }, new { groupId = outro, optionId = pesto, quantity = 1 }])).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Add([new { groupId = massa, optionId = Guid.NewGuid(), quantity = 1 }])).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Add([new { groupId = massa, optionId = tradicional, quantity = 1 }, new { groupId = massa, optionId = integral, quantity = 1 }])).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        // 40 + integral 5 + borda 8 + 2x bacon 8 = 61 por pizza.
        var added = await Add([new { groupId = massa, optionId = integral, quantity = 1 }, new { groupId = borda, optionId = catupiry, quantity = 1 }, new { groupId = adicionais, optionId = bacon, quantity = 2 }], 2m);
        added.StatusCode.ShouldBe(HttpStatusCode.OK, await added.Content.ReadAsStringAsync());
        var cart = (await added.Content.ReadFromJsonAsync<CartDto>(JsonOpts))!;
        var line = cart.Items.ShouldHaveSingleItem();
        line.UnitPrice.ShouldBe(61m);
        line.Options.ShouldBe("Massa: Integral · Borda: Catupiry · Adicionais: 2x Bacon");

        // Mesma pizza com outra massa vira outra linha; a mesma escolha soma na linha existente.
        cart = (await (await Add([new { groupId = massa, optionId = tradicional, quantity = 1 }])).Content.ReadFromJsonAsync<CartDto>(JsonOpts))!;
        cart.Items.Count.ShouldBe(2);
        cart = (await (await Add([new { groupId = massa, optionId = tradicional, quantity = 1 }])).Content.ReadFromJsonAsync<CartDto>(JsonOpts))!;
        cart.Items.Count.ShouldBe(2);
        var simple = cart.Items.Single(i => i.UnitPrice == 40m);
        simple.Quantity.ShouldBe(2m);

        // Alterar pela linha não mexe na outra pizza.
        var upd = await pub.PutAsJsonAsync($"/api/v1/public/ecommerce/cart/items/{pizza}", new { storefrontId, sessionToken = session, variantId = (Guid?)null, quantity = 1m, lineId = simple.Id });
        cart = (await upd.Content.ReadFromJsonAsync<CartDto>(JsonOpts))!;
        cart.Items.Single(i => i.Id == simple.Id).Quantity.ShouldBe(1m);
        cart.Items.Single(i => i.Id != simple.Id).Quantity.ShouldBe(2m);

        // O preço do complemento muda no painel: o resumo usa o preço atual, não o gravado no carrinho.
        (await client.PutAsJsonAsync($"/api/v1/catalog/modifier-groups/{massa}", new { name = "Massa", min = 1, max = 1, allowRepeat = false, pricing = "Sum", options = new[] { new { id = tradicional, name = "Tradicional", price = 0m, available = true }, new { id = integral, name = "Integral", price = 7m, available = true } } })).EnsureSuccessStatusCode();
        var previewRes = await pub.PostAsJsonAsync("/api/v1/public/ecommerce/checkout/preview", new { storefrontId, sessionToken = session, postalCode = "01001-000", shippingRuleId = Guid.Empty });
        previewRes.StatusCode.ShouldBe(HttpStatusCode.OK, await previewRes.Content.ReadAsStringAsync());
        var preview = (await previewRes.Content.ReadFromJsonAsync<CheckoutPreviewDto>(JsonOpts))!;
        preview.ItemsTotal.ShouldBe((2 * 63m) + 40m);
        preview.Lines.Single(l => l.LineId == line.Id).Options.ShouldBe("Massa: Integral · Borda: Catupiry · Adicionais: 2x Bacon");

        var res = await pub.PostAsJsonAsync("/api/v1/public/ecommerce/checkout", new
        {
            storefrontId,
            sessionToken = session,
            customer = new { name = "Bia", email = "bia@teste.com", phone = "11933334444", document = (string?)null },
            address = new { postalCode = "01001-000", street = "Rua A", number = "1", complement = (string?)null, neighborhood = "Sé", city = "São Paulo", state = "SP" },
            shippingRuleId = Guid.Empty,
            paymentMethod = "pix",
            idempotencyKey = $"idemp-{Guid.NewGuid():N}",
        });
        res.StatusCode.ShouldBe(HttpStatusCode.OK, await res.Content.ReadAsStringAsync());
        var result = (await res.Content.ReadFromJsonAsync<CheckoutResultDto>(JsonOpts))!;
        result.TotalAmount.ShouldBe(166m + 20m);

        // O pedido em Vendas recalcula e congela os complementos na linha.
        var order = await client.GetFromJsonAsync<JsonElement>($"/api/v1/sales/orders/{result.OrderId}");
        order.GetProperty("total").GetDecimal().ShouldBe(186m);
        var full = order.GetProperty("lines").EnumerateArray().Single(l => l.GetProperty("unitPrice").GetDecimal() == 63m);
        full.GetProperty("modifiers").EnumerateArray().Select(m => m.GetProperty("name").GetString()).ShouldBe(["Integral", "Catupiry", "Bacon"], ignoreOrder: true);
    }

    [Fact]
    public async Task CA_FOOD_02_complemento_indisponivel_depois_de_ir_ao_carrinho_bloqueia_o_checkout()
    {
        var client = fixture.Factory.ClientFor(Guid.CreateVersion7(), "*");
        var domain = $"loja-pizza2-{Guid.NewGuid():N}.mawi.test";
        var sf = await client.PutAsJsonAsync("/api/v1/storefront", new { name = "Pizzaria 2", type = "Ecommerce", primaryDomain = domain });
        var storefrontId = Guid.Parse((await sf.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetString()!);
        await client.PostAsync("/api/v1/storefront/publish", null);
        var massa = await (await client.PostAsJsonAsync("/api/v1/catalog/modifier-groups", new { name = "Massa", min = 1, max = 1, allowRepeat = false, pricing = "Sum", options = new[] { new { id = Guid.Empty, name = "Fina", price = 0m, available = true } } })).Content.ReadFromJsonAsync<Guid>();
        var groups = (await client.GetFromJsonAsync<List<JsonElement>>("/api/v1/catalog/modifier-groups"))!;
        var fina = Guid.Parse(groups.Single().GetProperty("options")[0].GetProperty("id").GetString()!);
        var pizza = await (await client.PostAsJsonAsync("/api/v1/catalog/items", new { name = "Pizza", type = "Product", unit = "UN", price = 30m, trackStock = false, channels = new[] { "ecommerce" }, modifierGroupIds = new[] { massa } })).Content.ReadFromJsonAsync<Guid>();

        var pub = fixture.Factory.CreateClient();
        pub.DefaultRequestHeaders.Host = domain;
        var session = $"sess-{Guid.NewGuid():N}";
        (await pub.PostAsJsonAsync("/api/v1/public/ecommerce/cart/items", new { storefrontId, sessionToken = session, itemId = pizza, quantity = 1m, modifiers = new[] { new { groupId = massa, optionId = fina, quantity = 1 } } })).EnsureSuccessStatusCode();

        (await client.PutAsJsonAsync($"/api/v1/catalog/modifier-groups/{massa}", new { name = "Massa", min = 1, max = 1, allowRepeat = false, pricing = "Sum", options = new[] { new { id = fina, name = "Fina", price = 0m, available = false } } })).EnsureSuccessStatusCode();

        var preview = await pub.PostAsJsonAsync("/api/v1/public/ecommerce/checkout/preview", new { storefrontId, sessionToken = session, postalCode = "01001-000", shippingRuleId = Guid.Empty });
        preview.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await preview.Content.ReadAsStringAsync()).ShouldContain("ecommerce.item_options_invalid");
    }

    [Fact]
    public async Task Ecommerce_extensoes_reviews_wishlist_avise_me_abandono_feeds_leads_e_expiracao()
    {
        var tenantId = Guid.CreateVersion7();
        var client = fixture.Factory.ClientFor(tenantId, "*");
        var publicClient = fixture.Factory.CreateClient();

        var primaryDomain = $"loja-ext-{Guid.NewGuid():N}.mawi.test";

        // Setup Loja
        var sfRes = await client.PutAsJsonAsync("/api/v1/storefront", new
        {
            name = "E-Commerce Extensões",
            type = "Ecommerce",
            primaryDomain = primaryDomain
        });
        sfRes.StatusCode.ShouldBe(HttpStatusCode.OK);
        var sfJson = await sfRes.Content.ReadFromJsonAsync<JsonElement>();
        var storefrontId = Guid.Parse(sfJson.GetProperty("id").GetString()!);

        await client.PostAsync("/api/v1/storefront/publish", null);
        publicClient.DefaultRequestHeaders.Host = primaryDomain;

        // Setup Produtos
        var item1Res = await client.PostAsJsonAsync("/api/v1/catalog/items", new
        {
            name = "Tênis Running Pro",
            sku = "TEN-RUN-01",
            type = "Product",
            unit = "UN",
            price = 350.00m,
            trackStock = true
        });
        item1Res.StatusCode.ShouldBe(HttpStatusCode.Created);
        var itemCompradoId = await item1Res.Content.ReadFromJsonAsync<Guid>();

        var item2Res = await client.PostAsJsonAsync("/api/v1/catalog/items", new
        {
            name = "Jaqueta Corta Vento",
            sku = "JAQ-COR-01",
            type = "Product",
            unit = "UN",
            price = 280.00m,
            trackStock = true
        });
        item2Res.StatusCode.ShouldBe(HttpStatusCode.Created);
        var itemNaoCompradoId = await item2Res.Content.ReadFromJsonAsync<Guid>();

        // Autenticar Comprador
        var sessionToken = $"sess-ext-{Guid.NewGuid():N}";
        var buyerEmail = "compradora@teste.com";

        await publicClient.PostAsJsonAsync("/api/v1/public/ecommerce/auth/send-code", new
        {
            storefrontId = storefrontId,
            recipient = buyerEmail,
            channel = "Email"
        });

        var code = await LastLoginCodeAsync(tenantId, buyerEmail);

        var verifyRes = await publicClient.PostAsJsonAsync("/api/v1/public/ecommerce/auth/verify-code", new
        {
            storefrontId = storefrontId,
            recipient = buyerEmail,
            code = code,
            sessionToken = sessionToken
        });
        var authDto = (await verifyRes.Content.ReadFromJsonAsync<BuyerAuthDto>(JsonOpts))!;

        // Realizar compra do itemCompradoId para habilitar avaliação
        await publicClient.PostAsJsonAsync("/api/v1/public/ecommerce/cart/items", new
        {
            storefrontId = storefrontId,
            sessionToken = sessionToken,
            itemId = itemCompradoId,
            quantity = 1m
        });

        await publicClient.PostAsJsonAsync("/api/v1/public/ecommerce/checkout", new
        {
            storefrontId = storefrontId,
            sessionToken = sessionToken,
            customer = new
            {
                name = "Compradora Avaliadora",
                email = buyerEmail,
                phone = "11999990000",
                document = "12345678909"
            },
            address = new
            {
                postalCode = "01001-000",
                street = "Av Paulista",
                number = "1000",
                complement = "cj 10",
                neighborhood = "Bela Vista",
                city = "São Paulo",
                state = "SP"
            },
            shippingRuleId = Guid.Empty, // loja sem regras: entrega padrão
            paymentMethod = "pix",
            idempotencyKey = $"idemp-ext-{Guid.NewGuid():N}",
            storefrontMode = "Ecommerce"
        });

        // Configurar client autenticado do comprador
        var buyerClient = fixture.Factory.CreateClient();
        buyerClient.DefaultRequestHeaders.Host = primaryDomain;
        buyerClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", authDto.Token);

        // 1. AVALIAÇÕES (F4-BE-07 / CA-ECO-04)
        // Tentar avaliar produto NÃO comprado -> 403 Forbidden
        var reviewFailRes = await buyerClient.PostAsJsonAsync($"/api/v1/public/ecommerce/products/{itemNaoCompradoId}/reviews", new
        {
            storefrontId = storefrontId,
            rating = 5,
            title = "Muito bom",
            comment = "Gostei muito do produto."
        });
        reviewFailRes.StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        // Avaliar produto COMPRADO -> Sucesso (Pending)
        var reviewOkRes = await buyerClient.PostAsJsonAsync($"/api/v1/public/ecommerce/products/{itemCompradoId}/reviews", new
        {
            storefrontId = storefrontId,
            rating = 5,
            title = "Excelente tênis",
            comment = "Tênis super confortável para correr."
        });
        reviewOkRes.StatusCode.ShouldBe(HttpStatusCode.OK);
        var reviewDto = (await reviewOkRes.Content.ReadFromJsonAsync<ProductReviewDto>(JsonOpts))!;
        reviewDto.Status.ShouldBe("Pending");

        // Listagem pública não exibe review pendente
        var pubReviewsRes = await publicClient.GetAsync($"/api/v1/public/ecommerce/products/{itemCompradoId}/reviews?storefrontId={storefrontId}");
        pubReviewsRes.StatusCode.ShouldBe(HttpStatusCode.OK);
        var pubReviews = await pubReviewsRes.Content.ReadFromJsonAsync<List<ProductReviewDto>>(JsonOpts);
        pubReviews!.ShouldBeEmpty();

        // Moderação: Aprovar review no backoffice
        var approveRes = await client.PostAsJsonAsync($"/api/v1/ecommerce/reviews/{reviewDto.Id}/approve", new { notes = "Avaliação legítima" });
        approveRes.StatusCode.ShouldBe(HttpStatusCode.OK);

        // Agora listagem pública exibe a avaliação aprovada
        pubReviewsRes = await publicClient.GetAsync($"/api/v1/public/ecommerce/products/{itemCompradoId}/reviews?storefrontId={storefrontId}");
        pubReviews = await pubReviewsRes.Content.ReadFromJsonAsync<List<ProductReviewDto>>(JsonOpts);
        pubReviews!.Count.ShouldBe(1);
        pubReviews[0].Title.ShouldBe("Excelente tênis");

        // 2. FAVORITOS / WISHLIST (F4-BE-07)
        var addFavRes = await buyerClient.PostAsync($"/api/v1/public/ecommerce/wishlist/{itemNaoCompradoId}?storefrontId={storefrontId}", null);
        addFavRes.StatusCode.ShouldBe(HttpStatusCode.OK);

        var listFavRes = await buyerClient.GetAsync($"/api/v1/public/ecommerce/wishlist?storefrontId={storefrontId}");
        listFavRes.StatusCode.ShouldBe(HttpStatusCode.OK);
        var favs = await listFavRes.Content.ReadFromJsonAsync<List<WishlistItemDto>>(JsonOpts);
        favs!.Any(f => f.ItemId == itemNaoCompradoId).ShouldBeTrue();

        var remFavRes = await buyerClient.DeleteAsync($"/api/v1/public/ecommerce/wishlist/{itemNaoCompradoId}?storefrontId={storefrontId}");
        remFavRes.StatusCode.ShouldBe(HttpStatusCode.OK);

        // 3. AVISE-ME QUANDO VOLTAR AO ESTOQUE (F4-BE-07)
        var backInStockRes = await publicClient.PostAsJsonAsync("/api/v1/public/ecommerce/back-in-stock", new
        {
            storefrontId = storefrontId,
            itemId = itemNaoCompradoId,
            email = "interessado@teste.com"
        });
        backInStockRes.StatusCode.ShouldBe(HttpStatusCode.OK);

        // 4. MODO VITRINE & LEADS (F4-BE-10)
        var leadRes = await publicClient.PostAsJsonAsync("/api/v1/public/ecommerce/leads", new
        {
            storefrontId = storefrontId,
            itemId = itemNaoCompradoId,
            name = "Interessado Atacado",
            email = "contato@empresa.com",
            phone = "11988887777",
            message = "Gostaria de saber o valor para 100 peças."
        });
        leadRes.StatusCode.ShouldBe(HttpStatusCode.OK);
        var leadDto = (await leadRes.Content.ReadFromJsonAsync<ShowcaseLeadDto>(JsonOpts))!;
        leadDto.Status.ShouldBe("New");

        var listLeadsRes = await client.GetAsync($"/api/v1/ecommerce/leads?storefrontId={storefrontId}");
        listLeadsRes.StatusCode.ShouldBe(HttpStatusCode.OK);

        var updateLeadRes = await client.PutAsJsonAsync($"/api/v1/ecommerce/leads/{leadDto.Id}/status", new { status = "Contacted" });
        updateLeadRes.StatusCode.ShouldBe(HttpStatusCode.OK);
        // Situação fora do funil (novo, contatado, convertido, descartado) é recusada.
        (await client.PutAsJsonAsync($"/api/v1/ecommerce/leads/{leadDto.Id}/status", new { status = "<script>" })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        // 5. FEEDS E SEO (F4-BE-09)
        var sitemapRes = await publicClient.GetAsync($"/api/v1/public/ecommerce/sitemap.xml?storefrontId={storefrontId}");
        sitemapRes.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await sitemapRes.Content.ReadAsStringAsync()).ShouldContain("<urlset");

        var robotsRes = await publicClient.GetAsync("/api/v1/public/ecommerce/robots.txt");
        robotsRes.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await robotsRes.Content.ReadAsStringAsync()).ShouldContain("User-agent: *");

        var gmRes = await publicClient.GetAsync($"/api/v1/public/ecommerce/feeds/google-merchant.xml?storefrontId={storefrontId}");
        gmRes.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await gmRes.Content.ReadAsStringAsync()).ShouldContain("<rss version=\"2.0\"");

        var metaRes = await publicClient.GetAsync($"/api/v1/public/ecommerce/feeds/meta-catalog.csv?storefrontId={storefrontId}");
        metaRes.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await metaRes.Content.ReadAsStringAsync()).ShouldContain("id,title,description");

        // 6. CARRINHO ABANDONADO (F4-BE-08)
        var processCartsRes = await client.PostAsJsonAsync("/api/v1/ecommerce/abandoned-carts/process", new { storefrontId = storefrontId });
        processCartsRes.StatusCode.ShouldBe(HttpStatusCode.OK);

        var listCartsRes = await client.GetAsync($"/api/v1/ecommerce/abandoned-carts?storefrontId={storefrontId}");
        listCartsRes.StatusCode.ShouldBe(HttpStatusCode.OK);
        // O painel não recebe o token da sessão do carrinho (daria acesso ao carrinho do comprador).
        (await listCartsRes.Content.ReadAsStringAsync()).ShouldNotContain("sessionToken");

        // 7. EXPIRAÇÃO DE SESSÕES / RESERVAS DE ESTOQUE (F4-BE-06 & RN-ECO-02)
        var expireRes = await client.PostAsync("/api/v1/ecommerce/checkout/expire-sessions", null);
        expireRes.StatusCode.ShouldBe(HttpStatusCode.OK);
    }
}
