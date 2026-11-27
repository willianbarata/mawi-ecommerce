using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Orbe.Api.IntegrationTests.Infrastructure;
using Orbe.Modules.Ecommerce.Contracts;
using Orbe.Modules.Ecommerce.Infrastructure;
using Orbe.Testing;
using Shouldly;
using Xunit;

namespace Orbe.Api.IntegrationTests.Modules;

[Collection(ApiCollection.Name)]
public sealed class EcommerceEndpointTests(ApiFixture fixture)
{
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task Ecommerce_fluxo_completo_carrinho_frete_login_sem_senha_e_checkout()
    {
        var tenantId = Guid.CreateVersion7();
        var client = fixture.Factory.ClientFor(tenantId, "*");
        var publicClient = fixture.Factory.CreateClient();

        var primaryDomain = $"loja-{Guid.NewGuid():N}.orbe.test";

        // 1. Setup de Loja
        var sfReq = new
        {
            name = "E-Commerce Alpha",
            type = "Ecommerce",
            primaryDomain = primaryDomain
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
            methodName = "Frete Grátis Especial",
            amount = 0m,
            estimatedDays = 5
        };
        var shippingRes = await publicClient.PostAsJsonAsync("/api/v1/public/ecommerce/cart/shipping", shippingReq);
        shippingRes.StatusCode.ShouldBe(HttpStatusCode.OK);
        cart = await shippingRes.Content.ReadFromJsonAsync<CartDto>(JsonOpts);
        cart!.Total.ShouldBe(180.00m); // 200 - 20 + 0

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

        // Obter código do banco para o teste
        string generatedCode;
        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EcommerceDbContext>();
            var loginCode = await db.CustomerLoginCodes
                .IgnoreQueryFilters()
                .Where(c => c.StorefrontId == storefrontId && c.Recipient == buyerEmail)
                .OrderByDescending(c => c.CreatedAt)
                .FirstAsync();
            generatedCode = loginCode.Code;
        }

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
            shippingMethodName = "Frete Grátis Especial",
            shippingAmount = 0m,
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
            shippingMethodName = "Retirada",
            shippingAmount = 0m,
            paymentMethod = "whatsapp",
            idempotencyKey = $"idemp-wa-{Guid.NewGuid():N}",
            storefrontMode = "WhatsAppCatalog"
        };

        var waRes = await publicClient.PostAsJsonAsync("/api/v1/public/ecommerce/checkout", waCheckoutReq);
        waRes.StatusCode.ShouldBe(HttpStatusCode.OK);
        var waResult = await waRes.Content.ReadFromJsonAsync<CheckoutResultDto>(JsonOpts);
        waResult.ShouldNotBeNull();
        waResult.WhatsAppUrl.ShouldNotBeNull();
        waResult.WhatsAppUrl.ShouldStartWith("https://wa.me/5511977776666?text=");
        waResult.WhatsAppUrl.ShouldContain("Novo%20Pedido");
    }
}
