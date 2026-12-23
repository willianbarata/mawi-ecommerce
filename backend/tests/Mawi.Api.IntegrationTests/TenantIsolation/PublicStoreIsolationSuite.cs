using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Mawi.Api.IntegrationTests.Infrastructure;

namespace Mawi.Api.IntegrationTests.TenantIsolation;

/// <summary>
/// Isolamento das rotas públicas da loja (/api/v1/public/*): o comprador da loja B (domínio da B, sem login no painel)
/// usa ids, tokens e códigos da loja A e não enxerga nem altera nada da empresa A.
/// </summary>
public sealed record PublicWorld(
    Guid TenantA,
    string HostA,
    string HostB,
    Guid StoreA,
    Guid StoreB,
    Guid ItemA,
    Guid ItemB,
    string CartSessionA,
    Guid CheckoutA,
    string BuyerTokenA,
    Guid ShippingRuleA,
    HttpClient AdminA,
    Guid FoodItemA,
    string FoodTokenA,
    string TableTokenA,
    string PreorderTokenA,
    Guid BookingServiceA,
    Guid BookingProfessionalA,
    string AppointmentTokenA,
    Guid ClassA,
    string QuoteTokenA,
    string TrackingTokenA,
    string ProofTokenA,
    string LoyaltyTokenA,
    string SurveyTokenA,
    Guid PhotoA);

public sealed record PublicIsolationScenario(string Method, string RoutePattern, Func<PublicWorld, HttpClient, Func<string, HttpClient>, Task> ActAndAssert);

public static class PublicIsolationScenarios
{
    private const string Eco = "/api/v1/public/ecommerce";
    private const string Sf = "/api/v1/public/storefront";
    private const string Cat = "/api/v1/public/catalog";
    private const string Menu = "/api/v1/public/menu";

    /// <summary>Texto presente em todos os dados da empresa A: nenhuma resposta na loja B pode contê-lo.</summary>
    public const string Secret = "Segredo";

    private static async Task Blocked(HttpResponseMessage r, params HttpStatusCode[] allowed)
    {
        var body = await r.Content.ReadAsStringAsync();
        allowed.ShouldContain(r.StatusCode, body);
        body.ShouldNotContain(Secret, Case.Insensitive);
    }

    private static async Task NoSecret(HttpResponseMessage r)
    {
        var body = await r.Content.ReadAsStringAsync();
        body.ShouldNotContain(Secret, Case.Insensitive);
    }

    /// <summary>O carrinho do A continua com o item, intacto.</summary>
    private static async Task CartAIntact(PublicWorld w, Func<string, HttpClient> anon)
    {
        var cart = await anon(w.HostA).GetFromJsonAsync<JsonElement>($"{Eco}/cart?storefrontId={w.StoreA}&sessionToken={w.CartSessionA}");
        var items = cart.GetProperty("items");
        items.GetArrayLength().ShouldBe(1);
        items[0].GetProperty("quantity").GetDecimal().ShouldBe(1m);
    }

    private static HttpClient WithBuyer(HttpClient c, string token)
    {
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return c;
    }

    public static IReadOnlyList<PublicIsolationScenario> All { get; } =
    [
        // Carrinho
        new("GET", $"{Eco}/cart", async (w, b, anon) =>
        {
            await Blocked(await b.GetAsync($"{Eco}/cart?storefrontId={w.StoreA}&sessionToken={w.CartSessionA}"), HttpStatusCode.NotFound);
            // Mesmo com o token de sessão do A, na loja B o carrinho é outro (vazio).
            var own = await b.GetFromJsonAsync<JsonElement>($"{Eco}/cart?storefrontId={w.StoreB}&sessionToken={w.CartSessionA}");
            own.GetProperty("items").GetArrayLength().ShouldBe(0);
        }),
        new("POST", $"{Eco}/cart/items", async (w, b, _) =>
        {
            await Blocked(await b.PostAsJsonAsync($"{Eco}/cart/items", new { storefrontId = w.StoreB, sessionToken = $"s-{Guid.NewGuid():N}", itemId = w.ItemA, quantity = 1m }), HttpStatusCode.NotFound);
            await Blocked(await b.PostAsJsonAsync($"{Eco}/cart/items", new { storefrontId = w.StoreA, sessionToken = w.CartSessionA, itemId = w.ItemB, quantity = 1m }), HttpStatusCode.NotFound);
        }),
        new("PUT", $"{Eco}/cart/items/{{itemId:guid}}", async (w, b, anon) =>
        {
            await Blocked(await b.PutAsJsonAsync($"{Eco}/cart/items/{w.ItemA}", new { storefrontId = w.StoreA, sessionToken = w.CartSessionA, variantId = (Guid?)null, quantity = 50m }), HttpStatusCode.NotFound);
            await Blocked(await b.PutAsJsonAsync($"{Eco}/cart/items/{w.ItemA}", new { storefrontId = w.StoreB, sessionToken = w.CartSessionA, variantId = (Guid?)null, quantity = 50m }), HttpStatusCode.NotFound, HttpStatusCode.OK);
            await CartAIntact(w, anon);
        }),
        new("DELETE", $"{Eco}/cart/items/{{itemId:guid}}", async (w, b, anon) =>
        {
            await Blocked(await b.DeleteAsync($"{Eco}/cart/items/{w.ItemA}?storefrontId={w.StoreA}&sessionToken={w.CartSessionA}"), HttpStatusCode.NotFound);
            await Blocked(await b.DeleteAsync($"{Eco}/cart/items/{w.ItemA}?storefrontId={w.StoreB}&sessionToken={w.CartSessionA}"), HttpStatusCode.NotFound, HttpStatusCode.OK);
            await CartAIntact(w, anon);
        }),
        new("POST", $"{Eco}/cart/coupon", async (w, b, _) =>
        {
            var session = $"s-{Guid.NewGuid():N}";
            (await b.PostAsJsonAsync($"{Eco}/cart/items", new { storefrontId = w.StoreB, sessionToken = session, itemId = w.ItemB, quantity = 1m })).EnsureSuccessStatusCode();
            // Cupom cadastrado só na empresa A não vale na B.
            await Blocked(await b.PostAsJsonAsync($"{Eco}/cart/coupon", new { storefrontId = w.StoreB, sessionToken = session, couponCode = "SEGREDOA" }), HttpStatusCode.BadRequest);
        }),
        new("DELETE", $"{Eco}/cart/coupon", async (w, b, anon) =>
        {
            await Blocked(await b.DeleteAsync($"{Eco}/cart/coupon?storefrontId={w.StoreA}&sessionToken={w.CartSessionA}"), HttpStatusCode.NotFound);
            var cart = await anon(w.HostA).GetFromJsonAsync<JsonElement>($"{Eco}/cart?storefrontId={w.StoreA}&sessionToken={w.CartSessionA}");
            cart.GetProperty("couponCode").GetString().ShouldBe("SEGREDOA");
        }),
        new("POST", $"{Eco}/cart/shipping", async (w, b, _) =>
        {
            var session = $"s-{Guid.NewGuid():N}";
            (await b.PostAsJsonAsync($"{Eco}/cart/items", new { storefrontId = w.StoreB, sessionToken = session, itemId = w.ItemB, quantity = 1m })).EnsureSuccessStatusCode();
            await Blocked(await b.PostAsJsonAsync($"{Eco}/cart/shipping", new { storefrontId = w.StoreB, sessionToken = session, postalCode = "01001-000", shippingRuleId = w.ShippingRuleA }), HttpStatusCode.BadRequest);
        }),
        new("POST", $"{Eco}/shipping/quote", async (w, b, _) =>
        {
            await Blocked(await b.PostAsJsonAsync($"{Eco}/shipping/quote", new { storefrontId = w.StoreA, postalCode = "01001-000", cartSubtotal = 10m }), HttpStatusCode.NotFound);
            await Blocked(await b.PostAsJsonAsync($"{Eco}/shipping/quote", new { storefrontId = w.StoreB, postalCode = "01001-000", cartSubtotal = 10m }), HttpStatusCode.OK);
        }),

        // Login do comprador e conta
        new("POST", $"{Eco}/auth/send-code", async (w, b, _) =>
            await Blocked(await b.PostAsJsonAsync($"{Eco}/auth/send-code", new { storefrontId = w.StoreA, recipient = "ana.segredo@teste.com", channel = "Email" }), HttpStatusCode.NotFound)),
        new("POST", $"{Eco}/auth/verify-code", async (w, b, anon) =>
        {
            // O código pedido na loja A não abre sessão na loja B (nem com o id da loja A).
            (await anon(w.HostA).PostAsJsonAsync($"{Eco}/auth/send-code", new { storefrontId = w.StoreA, recipient = "bia.segredo@teste.com", channel = "Email" })).EnsureSuccessStatusCode();
            var code = await PublicStoreIsolationSuite.LastCodeAsync(w.TenantA, "bia.segredo@teste.com");
            await Blocked(await b.PostAsJsonAsync($"{Eco}/auth/verify-code", new { storefrontId = w.StoreB, recipient = "bia.segredo@teste.com", code }), HttpStatusCode.BadRequest);
            await Blocked(await b.PostAsJsonAsync($"{Eco}/auth/verify-code", new { storefrontId = w.StoreA, recipient = "bia.segredo@teste.com", code }), HttpStatusCode.NotFound);
        }),
        new("GET", $"{Eco}/account/orders", async (w, b, anon) =>
        {
            await Blocked(await WithBuyer(b, w.BuyerTokenA).GetAsync($"{Eco}/account/orders"), HttpStatusCode.Unauthorized);
            var own = await WithBuyer(anon(w.HostA), w.BuyerTokenA).GetFromJsonAsync<JsonElement>($"{Eco}/account/orders");
            own.GetArrayLength().ShouldBe(1);
        }),

        // Checkout
        new("POST", $"{Eco}/checkout/preview", async (w, b, _) =>
        {
            await Blocked(await b.PostAsJsonAsync($"{Eco}/checkout/preview", new { storefrontId = w.StoreA, sessionToken = w.CartSessionA }), HttpStatusCode.NotFound);
            await Blocked(await b.PostAsJsonAsync($"{Eco}/checkout/preview", new { storefrontId = w.StoreB, sessionToken = w.CartSessionA }), HttpStatusCode.BadRequest, HttpStatusCode.NotFound);
        }),
        new("POST", $"{Eco}/checkout", async (w, b, anon) =>
        {
            object Body(Guid store) => new
            {
                storefrontId = store,
                sessionToken = w.CartSessionA,
                customer = new { name = "Invasor", email = "invasor@teste.com", phone = "11900000000", document = (string?)null },
                address = new { postalCode = "01001-000", street = "Rua", number = "1", complement = (string?)null, neighborhood = "Sé", city = "São Paulo", state = "SP" },
                shippingRuleId = Guid.Empty,
                paymentMethod = "pix",
                idempotencyKey = $"k-{Guid.NewGuid():N}",
            };
            await Blocked(await b.PostAsJsonAsync($"{Eco}/checkout", Body(w.StoreA)), HttpStatusCode.NotFound);
            await Blocked(await b.PostAsJsonAsync($"{Eco}/checkout", Body(w.StoreB)), HttpStatusCode.BadRequest);
            await CartAIntact(w, anon);
        }),
        new("GET", $"{Eco}/checkout/{{id:guid}}", async (w, b, anon) =>
        {
            await Blocked(await b.GetAsync($"{Eco}/checkout/{w.CheckoutA}"), HttpStatusCode.NotFound);
            (await anon(w.HostA).GetAsync($"{Eco}/checkout/{w.CheckoutA}")).StatusCode.ShouldBe(HttpStatusCode.OK);
        }),

        new("POST", $"{Eco}/checkout/{{id:guid}}/payments", async (w, b, anon) =>
        {
            await Blocked(await b.PostAsync($"{Eco}/checkout/{w.CheckoutA}/payments", null), HttpStatusCode.NotFound);
            (await anon(w.HostA).GetAsync($"{Eco}/checkout/{w.CheckoutA}")).StatusCode.ShouldBe(HttpStatusCode.OK);
        }),
        new("GET", $"{Eco}/payment-options", async (w, b, anon) =>
        {
            // O desconto configurado pela A aparece só na loja da A.
            (await w.AdminA.PutAsJsonAsync("/api/v1/payments/channels/Storefront", new
            {
                allowPix = true, pixDiscountPercent = 7m, allowCreditCard = false, maxInstallments = 1, maxInstallmentsWithoutInterest = 1, monthlyInterestRate = 0m, minInstallmentAmount = 5m,
                allowBoleto = false, boletoDiscountPercent = 0m, boletoDueDays = 3, allowCash = false, allowStoreCredit = false, allowCustomerCredit = false, maxCreditInstallments = 1, isActive = true,
            })).EnsureSuccessStatusCode();
            static async Task<decimal> Discount(HttpClient c) => (await c.GetFromJsonAsync<JsonElement>($"{Eco}/payment-options")).GetProperty("pixDiscountPercent").GetDecimal();
            (await Discount(anon(w.HostA))).ShouldBe(7m);
            (await Discount(b)).ShouldBe(0m);
        }),

        // Avaliações, favoritos, avise-me, leads
        new("GET", $"{Eco}/products/{{itemId:guid}}/reviews", async (w, b, _) =>
        {
            await Blocked(await b.GetAsync($"{Eco}/products/{w.ItemA}/reviews?storefrontId={w.StoreA}"), HttpStatusCode.NotFound);
            var r = await b.GetAsync($"{Eco}/products/{w.ItemA}/reviews?storefrontId={w.StoreB}");
            r.StatusCode.ShouldBe(HttpStatusCode.OK);
            (await r.Content.ReadAsStringAsync()).ShouldBe("[]");
        }),
        new("POST", $"{Eco}/products/{{itemId:guid}}/reviews", async (w, b, _) =>
            await Blocked(await WithBuyer(b, w.BuyerTokenA).PostAsJsonAsync($"{Eco}/products/{w.ItemA}/reviews", new { storefrontId = w.StoreB, rating = 1, title = "x", comment = "Invasão" }), HttpStatusCode.Unauthorized)),
        new("GET", $"{Eco}/wishlist", async (w, b, _) =>
            await Blocked(await WithBuyer(b, w.BuyerTokenA).GetAsync($"{Eco}/wishlist?storefrontId={w.StoreB}"), HttpStatusCode.Unauthorized)),
        new("POST", $"{Eco}/wishlist/{{itemId:guid}}", async (w, b, _) =>
            await Blocked(await WithBuyer(b, w.BuyerTokenA).PostAsync($"{Eco}/wishlist/{w.ItemA}?storefrontId={w.StoreB}", null), HttpStatusCode.Unauthorized)),
        new("DELETE", $"{Eco}/wishlist/{{itemId:guid}}", async (w, b, anon) =>
        {
            await Blocked(await WithBuyer(b, w.BuyerTokenA).DeleteAsync($"{Eco}/wishlist/{w.ItemA}?storefrontId={w.StoreB}"), HttpStatusCode.Unauthorized);
            var own = await WithBuyer(anon(w.HostA), w.BuyerTokenA).GetFromJsonAsync<JsonElement>($"{Eco}/wishlist?storefrontId={w.StoreA}");
            own.GetArrayLength().ShouldBe(1);
        }),
        new("POST", $"{Eco}/back-in-stock", async (w, b, _) =>
            await Blocked(await b.PostAsJsonAsync($"{Eco}/back-in-stock", new { storefrontId = w.StoreA, itemId = w.ItemA, variantId = (Guid?)null, email = "x@teste.com", phone = (string?)null }), HttpStatusCode.NotFound)),
        new("POST", $"{Eco}/leads", async (w, b, _) =>
        {
            await Blocked(await b.PostAsJsonAsync($"{Eco}/leads", new { storefrontId = w.StoreA, itemId = w.ItemA, name = "Lead invasor", email = "x@teste.com", phone = (string?)null, message = "oi" }), HttpStatusCode.NotFound);
            (await w.AdminA.GetStringAsync($"/api/v1/ecommerce/leads/?storefrontId={w.StoreA}")).ShouldNotContain("Lead invasor");
        }),

        // SEO e feeds
        new("GET", $"{Eco}/sitemap.xml", async (w, b, _) =>
        {
            await Blocked(await b.GetAsync($"{Eco}/sitemap.xml?storefrontId={w.StoreA}"), HttpStatusCode.NotFound);
            await Blocked(await b.GetAsync($"{Eco}/sitemap.xml?storefrontId={w.StoreB}"), HttpStatusCode.OK);
        }),
        new("GET", $"{Eco}/robots.txt", async (_, b, _) => await NoSecret(await b.GetAsync($"{Eco}/robots.txt"))),
        new("GET", $"{Eco}/feeds/google-merchant.xml", async (w, b, _) =>
        {
            await Blocked(await b.GetAsync($"{Eco}/feeds/google-merchant.xml?storefrontId={w.StoreA}"), HttpStatusCode.NotFound);
            await Blocked(await b.GetAsync($"{Eco}/feeds/google-merchant.xml?storefrontId={w.StoreB}"), HttpStatusCode.OK);
        }),
        new("GET", $"{Eco}/feeds/meta-catalog.csv", async (w, b, _) =>
        {
            await Blocked(await b.GetAsync($"{Eco}/feeds/meta-catalog.csv?storefrontId={w.StoreA}"), HttpStatusCode.NotFound);
            await Blocked(await b.GetAsync($"{Eco}/feeds/meta-catalog.csv?storefrontId={w.StoreB}"), HttpStatusCode.OK);
        }),

        // Loja (tema, páginas, políticas, redirecionamentos) e catálogo resolvidos pelo domínio
        new("GET", $"{Sf}/", async (_, b, _) => await Blocked(await b.GetAsync(Sf), HttpStatusCode.OK)),
        new("GET", $"{Sf}/pages/{{slug}}", async (_, b, _) => await Blocked(await b.GetAsync($"{Sf}/pages/pagina-segredo-a"), HttpStatusCode.NotFound)),
        new("GET", $"{Sf}/policies", async (_, b, _) => await Blocked(await b.GetAsync($"{Sf}/policies"), HttpStatusCode.OK)),
        new("GET", $"{Sf}/policies/{{type}}", async (_, b, _) => await Blocked(await b.GetAsync($"{Sf}/policies/Privacy"), HttpStatusCode.NotFound)),
        new("GET", $"{Sf}/redirects", async (_, b, _) =>
        {
            var r = await b.GetAsync($"{Sf}/redirects?path=/antiga-segredo");
            await Blocked(r, HttpStatusCode.OK, HttpStatusCode.NoContent, HttpStatusCode.NotFound);
            (await r.Content.ReadAsStringAsync()).ShouldNotContain("nova");
        }),
        new("GET", $"{Cat}/categories", async (_, b, _) => await Blocked(await b.GetAsync($"{Cat}/categories"), HttpStatusCode.OK)),
        new("GET", $"{Cat}/products", async (_, b, _) => await Blocked(await b.GetAsync($"{Cat}/products?q=segredo"), HttpStatusCode.OK)),
        // A loja A serve a própria foto (PublicCatalogTests cobre o redirecionamento); pela loja B, 404.
        new("GET", $"{Cat}/images/{{fileId:guid}}/{{variant}}", async (w, b, _) => await Blocked(await b.GetAsync($"{Cat}/images/{w.PhotoA}/medium"), HttpStatusCode.NotFound)),
        new("GET", $"{Cat}/facets", async (_, b, _) =>
        {
            var r = await b.GetAsync($"{Cat}/facets?q=segredo");
            await Blocked(r, HttpStatusCode.OK);
            (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("total").GetInt32().ShouldBe(0);
        }),
        new("GET", $"{Cat}/products/{{slugOrId}}", async (w, b, _) => await Blocked(await b.GetAsync($"{Cat}/products/{w.ItemA}"), HttpStatusCode.NotFound)),

        // Cardápio digital e delivery (F5): empresa resolvida pelo domínio
        new("GET", $"{Menu}/", async (_, b, _) => await Blocked(await b.GetAsync($"{Menu}"), HttpStatusCode.OK)),
        new("POST", $"{Menu}/orders/preview", async (w, b, _) =>
            await Blocked(await b.PostAsJsonAsync($"{Menu}/orders/preview", new { type = "Pickup", lines = new[] { new { itemId = w.FoodItemA, quantity = 1m } } }), HttpStatusCode.BadRequest)),
        new("POST", $"{Menu}/orders", async (w, b, _) =>
        {
            var body = new { type = "Pickup", lines = new[] { new { itemId = w.FoodItemA, quantity = 1m } }, customer = new { name = "Invasor", phone = "11900000000" }, paymentMethod = "CardOnDelivery", idempotencyKey = $"k-{Guid.NewGuid():N}" };
            await Blocked(await b.PostAsJsonAsync($"{Menu}/orders", body), HttpStatusCode.BadRequest);
            (await w.AdminA.GetStringAsync("/api/v1/foodservice/orders?scope=day")).ShouldNotContain("Invasor");
        }),
        new("GET", $"{Menu}/orders/{{token}}", async (w, b, anon) =>
        {
            await Blocked(await b.GetAsync($"{Menu}/orders/{w.FoodTokenA}"), HttpStatusCode.NotFound);
            (await anon(w.HostA).GetAsync($"{Menu}/orders/{w.FoodTokenA}")).StatusCode.ShouldBe(HttpStatusCode.OK);
        }),
        new("POST", "/api/v1/public/delivery/fee", async (_, b, _) =>
        {
            var r = await b.PostAsJsonAsync("/api/v1/public/delivery/fee", new { address = new { postalCode = "01001-000", street = "Rua", number = "1", district = "Bairro Segredo", city = "São Paulo", state = "SP" } });
            await Blocked(r, HttpStatusCode.OK);
            (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("deliverable").GetBoolean().ShouldBeFalse();
        }),

        // Mesa pelo QR (F8-BE-04): o código da mesa do A no domínio da B não existe.
        new("GET", "/api/v1/public/tables/{token}", async (w, b, _) => await Blocked(await b.GetAsync($"/api/v1/public/tables/{w.TableTokenA}"), HttpStatusCode.NotFound)),
        new("POST", "/api/v1/public/tables/{token}/orders", async (w, b, anon) =>
        {
            await Blocked(await b.PostAsJsonAsync($"/api/v1/public/tables/{w.TableTokenA}/orders", new { items = new[] { new { clientId = Guid.NewGuid(), itemId = w.FoodItemA, quantity = 1m } } }), HttpStatusCode.NotFound);
            var mine = await anon(w.HostA).GetFromJsonAsync<JsonElement>($"/api/v1/public/tables/{w.TableTokenA}");
            mine.GetProperty("items").GetArrayLength().ShouldBe(1);
        }),
        new("POST", "/api/v1/public/tables/{token}/call-waiter", async (w, b, _) => await Blocked(await b.PostAsync($"/api/v1/public/tables/{w.TableTokenA}/call-waiter", null), HttpStatusCode.NotFound)),
        new("POST", "/api/v1/public/tables/{token}/request-bill", async (w, b, anon) =>
        {
            await Blocked(await b.PostAsync($"/api/v1/public/tables/{w.TableTokenA}/request-bill", null), HttpStatusCode.NotFound);
            (await anon(w.HostA).GetFromJsonAsync<JsonElement>($"/api/v1/public/tables/{w.TableTokenA}")).GetProperty("billRequested").GetBoolean().ShouldBeFalse();
        }),
        // Encomendas (F8-BE-07): itens e encomendas da A não existem no domínio da B.
        new("GET", "/api/v1/public/menu/preorders/options", async (w, b, _) => await NoSecret(await b.GetAsync("/api/v1/public/menu/preorders/options"))),
        new("POST", "/api/v1/public/menu/preorders", async (w, b, _) => await Blocked(await b.PostAsJsonAsync("/api/v1/public/menu/preorders", new { customerName = "Invasor", customerPhone = "11977776666", readyDate = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(5).ToString("yyyy-MM-dd"), items = new[] { new { clientId = Guid.NewGuid(), itemId = w.FoodItemA, quantity = 1m } } }), HttpStatusCode.BadRequest)),
        new("GET", "/api/v1/public/menu/preorders/{token}", async (w, b, _) => await Blocked(await b.GetAsync($"/api/v1/public/menu/preorders/{w.PreorderTokenA}"), HttpStatusCode.NotFound)),
        // Logo da marca (Files): o arquivo da A não abre no domínio da B.
        new("GET", "/api/v1/public/files/{id:guid}", async (w, b, _) =>
        {
            var logo = await Mawi.Api.IntegrationTests.Modules.FilesEndpointTests.UploadAsync(w.AdminA, Mawi.Api.IntegrationTests.Modules.FilesEndpointTests.Png(20, 20), "logo.png", "image/png", "logo");
            var id = (await logo.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
            await Blocked(await b.GetAsync($"/api/v1/public/files/{id}"), HttpStatusCode.NotFound);
        }),
        // Agenda online (F9): serviço, profissional e reserva da A não existem no domínio da B.
        new("GET", "/api/v1/public/booking/services", async (w, b, _) => await NoSecret(await b.GetAsync("/api/v1/public/booking/services"))),
        new("GET", "/api/v1/public/booking/professionals", async (w, b, _) => await NoSecret(await b.GetAsync($"/api/v1/public/booking/professionals?serviceId={w.BookingServiceA}"))),
        new("GET", "/api/v1/public/booking/slots", async (w, b, _) => await Blocked(await b.GetAsync($"/api/v1/public/booking/slots?serviceId={w.BookingServiceA}&date={DateOnly.FromDateTime(DateTime.UtcNow).AddDays(3):yyyy-MM-dd}"), HttpStatusCode.BadRequest)),
        new("POST", "/api/v1/public/booking/appointments", async (w, b, _) => await Blocked(await b.PostAsJsonAsync("/api/v1/public/booking/appointments", new { serviceItemId = w.BookingServiceA, professionalId = w.BookingProfessionalA, startAt = DateTimeOffset.UtcNow.AddDays(3), customerName = "Invasor", customerPhone = "11966665555" }), HttpStatusCode.BadRequest)),
        new("GET", "/api/v1/public/booking/appointments/{token}", async (w, b, _) => await Blocked(await b.GetAsync($"/api/v1/public/booking/appointments/{w.AppointmentTokenA}"), HttpStatusCode.NotFound)),
        new("POST", "/api/v1/public/booking/appointments/{token}/confirm", async (w, b, _) => await Blocked(await b.PostAsync($"/api/v1/public/booking/appointments/{w.AppointmentTokenA}/confirm", null), HttpStatusCode.NotFound)),
        new("POST", "/api/v1/public/booking/appointments/{token}/cancel", async (w, b, anon) =>
        {
            await Blocked(await b.PostAsync($"/api/v1/public/booking/appointments/{w.AppointmentTokenA}/cancel", null), HttpStatusCode.NotFound);
            (await anon(w.HostA).GetFromJsonAsync<JsonElement>($"/api/v1/public/booking/appointments/{w.AppointmentTokenA}")).GetProperty("status").GetString().ShouldBe("Scheduled");
        }),
        new("POST", "/api/v1/public/booking/appointments/{token}/reschedule", async (w, b, anon) =>
        {
            await Blocked(await b.PostAsJsonAsync($"/api/v1/public/booking/appointments/{w.AppointmentTokenA}/reschedule", new { startAt = DateTimeOffset.UtcNow.AddDays(3) }), HttpStatusCode.NotFound);
            (await anon(w.HostA).GetFromJsonAsync<JsonElement>($"/api/v1/public/booking/appointments/{w.AppointmentTokenA}")).GetProperty("status").GetString().ShouldBe("Scheduled");
        }),
        new("GET", "/api/v1/public/booking/appointments/{token}/forms", async (w, b, _) => await Blocked(await b.GetAsync($"/api/v1/public/booking/appointments/{w.AppointmentTokenA}/forms"), HttpStatusCode.NotFound)),
        new("POST", "/api/v1/public/booking/appointments/{token}/forms/{templateId:guid}", async (w, b, _) =>
            await Blocked(await b.PostAsJsonAsync($"/api/v1/public/booking/appointments/{w.AppointmentTokenA}/forms/{Guid.NewGuid()}", new { answers = new Dictionary<string, string> { ["q"] = "Invasão" }, consentAccepted = true }), HttpStatusCode.NotFound)),
        new("GET", "/api/v1/public/booking/classes", async (w, b, _) => await NoSecret(await b.GetAsync("/api/v1/public/booking/classes"))),
        new("POST", "/api/v1/public/booking/classes/{id:guid}/bookings", async (w, b, anon) =>
        {
            await Blocked(await b.PostAsJsonAsync($"/api/v1/public/booking/classes/{w.ClassA}/bookings", new { customerName = "Invasor", customerPhone = "11966665555" }), HttpStatusCode.NotFound);
            var spots = (await anon(w.HostA).GetFromJsonAsync<JsonElement>("/api/v1/public/booking/classes")).EnumerateArray().Single(c => c.GetProperty("id").GetGuid() == w.ClassA).GetProperty("spotsLeft").GetInt32();
            spots.ShouldBe(5);
        }),
        new("POST", "/api/v1/public/booking/waitlist", async (w, b, _) => await Blocked(await b.PostAsJsonAsync("/api/v1/public/booking/waitlist", new { serviceItemId = w.BookingServiceA, professionalId = w.BookingProfessionalA, date = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(3), customerName = "Invasor", customerPhone = "11966665555" }), HttpStatusCode.NotFound)),

        // OS (F10): orçamento e acompanhamento pelos links secretos da A, chamados no domínio da B.
        new("GET", "/api/v1/public/service-orders/quotes/{token}", async (w, b, _) => await Blocked(await b.GetAsync($"/api/v1/public/service-orders/quotes/{w.QuoteTokenA}"), HttpStatusCode.NotFound)),
        new("POST", "/api/v1/public/service-orders/quotes/{token}/decision", async (w, b, anon) =>
        {
            await Blocked(await b.PostAsJsonAsync($"/api/v1/public/service-orders/quotes/{w.QuoteTokenA}/decision", new { version = 1, approvedItemIds = Array.Empty<Guid>(), approverName = "Invasor" }), HttpStatusCode.NotFound);
            (await anon(w.HostA).GetAsync($"/api/v1/public/service-orders/quotes/{w.QuoteTokenA}")).StatusCode.ShouldBe(HttpStatusCode.OK);
        }),
        new("GET", "/api/v1/public/service-orders/tracking/{token}", async (w, b, _) => await Blocked(await b.GetAsync($"/api/v1/public/service-orders/tracking/{w.TrackingTokenA}"), HttpStatusCode.NotFound)),
        new("GET", "/api/v1/public/service-orders/proofs/{token}", async (w, b, _) => await Blocked(await b.GetAsync($"/api/v1/public/service-orders/proofs/{w.ProofTokenA}"), HttpStatusCode.NotFound)),
        new("POST", "/api/v1/public/service-orders/proofs/{token}/decision", async (w, b, anon) =>
        {
            await Blocked(await b.PostAsJsonAsync($"/api/v1/public/service-orders/proofs/{w.ProofTokenA}/decision", new { approve = true, name = "Invasor" }), HttpStatusCode.NotFound);
            (await anon(w.HostA).GetFromJsonAsync<JsonElement>($"/api/v1/public/service-orders/proofs/{w.ProofTokenA}")).GetProperty("status").GetString().ShouldBe("Pending");
        }),
        // CRM (F11): contato pelo site, saldo de fidelidade e NPS pelos links da A, chamados no domínio da B.
        new("POST", "/api/v1/public/crm/leads", async (w, b, _) =>
        {
            var before = (await w.AdminA.GetFromJsonAsync<JsonElement>("/api/v1/crm/leads")).GetArrayLength();
            (await b.PostAsJsonAsync("/api/v1/public/crm/leads", new { name = "Contato no domínio B", phone = "11966665555" })).StatusCode.ShouldBe(HttpStatusCode.NoContent);
            (await w.AdminA.GetFromJsonAsync<JsonElement>("/api/v1/crm/leads")).GetArrayLength().ShouldBe(before);
        }),
        new("GET", "/api/v1/public/crm/loyalty/{token}", async (w, b, _) => await Blocked(await b.GetAsync($"/api/v1/public/crm/loyalty/{w.LoyaltyTokenA}"), HttpStatusCode.NotFound)),
        new("GET", "/api/v1/public/crm/surveys/{token}", async (w, b, _) => await Blocked(await b.GetAsync($"/api/v1/public/crm/surveys/{w.SurveyTokenA}"), HttpStatusCode.NotFound)),
        new("POST", "/api/v1/public/crm/surveys/{token}", async (w, b, anon) =>
        {
            await Blocked(await b.PostAsJsonAsync($"/api/v1/public/crm/surveys/{w.SurveyTokenA}", new { score = 0, comment = "Invasão" }), HttpStatusCode.NotFound);
            (await anon(w.HostA).GetFromJsonAsync<JsonElement>($"/api/v1/public/crm/surveys/{w.SurveyTokenA}")).GetProperty("answered").GetBoolean().ShouldBeFalse();
        }),
        new("POST", "/api/v1/public/service-orders/requests", async (w, b, _) =>
        {
            // Chamado aberto no domínio da B vira OS da B: a A não ganha OS nova.
            var before = (await w.AdminA.GetFromJsonAsync<JsonElement>("/api/v1/service-orders")).GetArrayLength();
            (await b.PostAsJsonAsync("/api/v1/public/service-orders/requests", new { name = "Invasor", phone = "11966665555", report = "Chamado no domínio B" })).StatusCode.ShouldBe(HttpStatusCode.OK);
            (await w.AdminA.GetFromJsonAsync<JsonElement>("/api/v1/service-orders")).GetArrayLength().ShouldBe(before);
        }),
    ];

    /// <summary>Rotas públicas sem dados de empresa (cadastro de novas empresas e catálogo de planos/segmentos).</summary>
    public static readonly string[] TenantAgnosticPrefixes = ["/api/v1/public/platform/"];
}

[Collection(ApiCollection.Name)]
public sealed class PublicStoreIsolationSuite(ApiFixture fixture)
{
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static PublicWorld? world;
    private static ApiFactory? factory;

    public static TheoryData<string, string> Scenarios()
    {
        var data = new TheoryData<string, string>();
        foreach (var s in PublicIsolationScenarios.All)
        {
            data.Add(s.Method, s.RoutePattern);
        }

        return data;
    }

    private HttpClient Anon(string host)
    {
        var c = fixture.Factory.CreateClient();
        c.DefaultRequestHeaders.Host = host;
        return c;
    }

    [Theory]
    [MemberData(nameof(Scenarios))]
    public async Task Comprador_da_loja_B_nao_acessa_dados_da_loja_A(string method, string route)
    {
        var w = await WorldAsync();
        var scenario = PublicIsolationScenarios.All.Single(s => s.Method == method && s.RoutePattern == route);
        await scenario.ActAndAssert(w, Anon(w.HostB), Anon);
    }

    /// <summary>Toda rota pública (/api/v1/public/*) precisa de cenário entre lojas de empresas diferentes.</summary>
    [Fact]
    public void Toda_rota_publica_tem_cenario_de_isolamento_entre_lojas()
    {
        var endpoints = fixture.Factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText?.StartsWith("/api/v1/public/", StringComparison.Ordinal) == true)
            .Where(e => !PublicIsolationScenarios.TenantAgnosticPrefixes.Any(p => e.RoutePattern.RawText!.StartsWith(p, StringComparison.Ordinal)))
            .SelectMany(e => (e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? ["*"]).Select(m => (Method: m, Route: e.RoutePattern.RawText!)))
            .ToList();

        endpoints.ShouldNotBeEmpty();
        var missing = endpoints
            .Where(e => !PublicIsolationScenarios.All.Any(s => s.Method == e.Method && s.RoutePattern == e.Route))
            .Select(e => $"{e.Method} {e.Route}")
            .ToList();
        missing.ShouldBeEmpty("Rotas públicas sem cenário de isolamento: " + string.Join(", ", missing));
    }

    internal static async Task<string> LastCodeAsync(Guid tenantId, string recipient)
    {
        using var scope = factory!.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<Mawi.Application.Abstractions.ITenantContextSetter>().SetTenant(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<Mawi.Modules.Notifications.Infrastructure.NotificationsDbContext>();
        var messages = await db.Messages.Where(m => m.Recipient == recipient).Select(m => new { m.Id, m.Body }).ToListAsync();
        var body = messages.OrderByDescending(m => m.Id.ToString("N"), StringComparer.Ordinal).First().Body;
        return System.Text.RegularExpressions.Regex.Match(body, @"\b\d{6}\b").Value;
    }

    /// <summary>Duas empresas com loja publicada; a A tem item, cupom, frete, página, política, redirecionamento, carrinho, pedido e comprador.</summary>
    private async Task<PublicWorld> WorldAsync()
    {
        await Gate.WaitAsync();
        try
        {
            if (world is not null && ReferenceEquals(factory, fixture.Factory))
            {
                return world;
            }

            factory = fixture.Factory;
            var tenantA = Guid.CreateVersion7();
            var tenantB = Guid.CreateVersion7();
            var hostA = $"segredo-a-{Guid.NewGuid():N}.mawi.test";
            var hostB = $"loja-b-{Guid.NewGuid():N}.mawi.test";
            var a = fixture.Factory.ClientFor(tenantA, "*");
            var b = fixture.Factory.ClientFor(tenantB, "*");

            async Task<Guid> Store(HttpClient admin, string name, string host)
            {
                var sf = await admin.PutAsJsonAsync("/api/v1/storefront", new { name, type = "Ecommerce", primaryDomain = host, description = name });
                sf.EnsureSuccessStatusCode();
                (await admin.PostAsync("/api/v1/storefront/publish", null)).EnsureSuccessStatusCode();
                return Guid.Parse((await sf.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetString()!);
            }

            async Task<Guid> Item(HttpClient admin, string name)
            {
                var r = await admin.PostAsJsonAsync("/api/v1/catalog/items", new { type = "Product", name, price = 10m, unit = "UN", trackStock = false, channels = new[] { "ecommerce" } });
                r.EnsureSuccessStatusCode();
                return await r.Content.ReadFromJsonAsync<Guid>();
            }

            var storeA = await Store(a, "Loja Segredo A", hostA);
            var storeB = await Store(b, "Loja B", hostB);
            var itemA = await Item(a, "Segredo do A Online");
            var photoA = (await (await Modules.FilesEndpointTests.UploadAsync(a, Modules.FilesEndpointTests.Png(64, 64), "foto.png", "image/png")).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
            var itemB = await Item(b, "Produto B");
            (await a.PostAsJsonAsync("/api/v1/catalog/categories", new { name = "Categoria Segredo A", order = 1 })).EnsureSuccessStatusCode();
            (await a.PostAsJsonAsync("/api/v1/sales/coupons", new { code = "SEGREDOA", kind = "Percent", value = 10m, isActive = true, channels = Array.Empty<string>() })).EnsureSuccessStatusCode();
            var rule = await a.PostAsJsonAsync("/api/v1/ecommerce/shipping/rules", new { storefrontId = storeA, name = "Frete Segredo A", type = "PostalCodeRange", price = 5m, estimatedDays = 1, startPostalCode = "01000-000", endPostalCode = "09999-999" });
            rule.EnsureSuccessStatusCode();
            var ruleA = Guid.Parse((await rule.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetString()!);
            (await a.PostAsJsonAsync("/api/v1/storefront/pages", new { slug = "pagina-segredo-a", title = "Página Segredo A", seoTitle = (string?)null, seoDescription = (string?)null, isPublished = true, blocks = Array.Empty<object>() })).EnsureSuccessStatusCode();
            (await a.PutAsJsonAsync("/api/v1/storefront/policies", new { type = "Privacy", title = "Privacidade Segredo A", content = "Texto Segredo A", isActive = true })).EnsureSuccessStatusCode();
            (await a.PostAsJsonAsync("/api/v1/storefront/redirects", new { sourcePath = "/antiga-segredo", targetPath = "/nova-segredo", isPermanent = true, isActive = true })).EnsureSuccessStatusCode();

            var pubA = Anon(hostA);

            // Comprador do A identificado por código.
            (await pubA.PostAsJsonAsync("/api/v1/public/ecommerce/auth/send-code", new { storefrontId = storeA, recipient = "comprador.segredo@teste.com", channel = "Email" })).EnsureSuccessStatusCode();
            var code = await LastCodeAsync(tenantA, "comprador.segredo@teste.com");
            var auth = await pubA.PostAsJsonAsync("/api/v1/public/ecommerce/auth/verify-code", new { storefrontId = storeA, recipient = "comprador.segredo@teste.com", code });
            auth.EnsureSuccessStatusCode();
            var buyerToken = (await auth.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString()!;
            var buyerClient = Anon(hostA);
            buyerClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", buyerToken);
            (await buyerClient.PostAsync($"/api/v1/public/ecommerce/wishlist/{itemA}?storefrontId={storeA}", null)).EnsureSuccessStatusCode();

            // Pedido do comprador A pelo checkout.
            var orderSession = $"s-{Guid.NewGuid():N}";
            (await pubA.PostAsJsonAsync("/api/v1/public/ecommerce/cart/items", new { storefrontId = storeA, sessionToken = orderSession, itemId = itemA, quantity = 1m })).EnsureSuccessStatusCode();
            var checkout = await pubA.PostAsJsonAsync("/api/v1/public/ecommerce/checkout", new
            {
                storefrontId = storeA,
                sessionToken = orderSession,
                customer = new { name = "Cliente Segredo A", email = "comprador.segredo@teste.com", phone = "11977776666", document = (string?)null },
                address = new { postalCode = "01001-000", street = "Rua Segredo", number = "1", complement = (string?)null, neighborhood = "Sé", city = "São Paulo", state = "SP" },
                shippingRuleId = ruleA,
                paymentMethod = "pix",
                idempotencyKey = $"k-{Guid.NewGuid():N}",
            });
            checkout.IsSuccessStatusCode.ShouldBeTrue(await checkout.Content.ReadAsStringAsync());
            var checkoutA = Guid.Parse((await checkout.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("sessionId").GetString()!);

            // Carrinho aberto do A, com cupom.
            var cartSession = $"s-{Guid.NewGuid():N}";
            (await pubA.PostAsJsonAsync("/api/v1/public/ecommerce/cart/items", new { storefrontId = storeA, sessionToken = cartSession, itemId = itemA, quantity = 1m })).EnsureSuccessStatusCode();
            (await pubA.PostAsJsonAsync("/api/v1/public/ecommerce/cart/coupon", new { storefrontId = storeA, sessionToken = cartSession, couponCode = "SEGREDOA" })).EnsureSuccessStatusCode();

            // Cardápio digital do A: item do canal "menu", área por bairro e um pedido com link de acompanhamento.
            (await a.PutAsJsonAsync("/api/v1/foodservice/settings", Mawi.Api.IntegrationTests.Modules.FoodSetup.Settings())).EnsureSuccessStatusCode();
            var foodItem = await (await a.PostAsJsonAsync("/api/v1/catalog/items", new { type = "Product", name = "Pizza Segredo A", price = 30m, unit = "UN", trackStock = false, channels = new[] { "menu" } })).Content.ReadFromJsonAsync<Guid>();
            (await a.PostAsJsonAsync("/api/v1/foodservice/delivery-areas", new { name = "Área Segredo", kind = "District", fee = 1m, etaMinMinutes = 5, etaMaxMinutes = 10, districts = new[] { "Bairro Segredo" }, isActive = true, sortOrder = 0 })).EnsureSuccessStatusCode();
            var foodOrder = await pubA.PostAsJsonAsync("/api/v1/public/menu/orders", new { type = "Pickup", lines = new[] { new { itemId = foodItem, quantity = 1m } }, customer = new { name = "Cliente Segredo A", phone = "11977776666" }, paymentMethod = "CardOnDelivery", idempotencyKey = $"k-{Guid.NewGuid():N}" });
            foodOrder.IsSuccessStatusCode.ShouldBeTrue(await foodOrder.Content.ReadAsStringAsync());
            var foodToken = (await foodOrder.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString()!;

            // Mesa do A com QR (F8): conta aberta com item.
            var area = await (await a.PostAsJsonAsync("/api/v1/foodservice/areas", new { name = "Salão Segredo", order = 0 })).Content.ReadFromJsonAsync<JsonElement>();
            var table = await (await a.PostAsJsonAsync("/api/v1/foodservice/tables", new { areaId = area.GetProperty("id").GetGuid(), number = "Segredo 1", seats = 4 })).Content.ReadFromJsonAsync<JsonElement>();
            var tableToken = table.GetProperty("qrToken").GetString()!;
            (await pubA.PostAsJsonAsync($"/api/v1/public/tables/{tableToken}/orders", new { items = new[] { new { clientId = Guid.NewGuid(), itemId = foodItem, quantity = 1m } } })).EnsureSuccessStatusCode();

            // Encomenda do A (F8-BE-07).
            (await a.PostAsJsonAsync("/api/v1/foodservice/preorder-products", new { itemId = foodItem, leadTimeHours = 0, dailyCapacity = 0, depositPercent = 0m })).EnsureSuccessStatusCode();
            var preorder = await pubA.PostAsJsonAsync("/api/v1/public/menu/preorders", new { customerName = "Cliente Segredo A", customerPhone = "11977776666", readyDate = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(5).ToString("yyyy-MM-dd"), items = new[] { new { clientId = Guid.NewGuid(), itemId = foodItem, quantity = 1m } } });
            preorder.IsSuccessStatusCode.ShouldBeTrue(await preorder.Content.ReadAsStringAsync());
            var preorderToken = (await preorder.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString()!;

            // Agenda online da A (F9).
            var serviceA = await (await a.PostAsJsonAsync("/api/v1/catalog/items", new { name = "Corte Segredo A", type = "Service", unit = "UN", price = 50m, trackStock = false, channels = new[] { "scheduling" } })).Content.ReadFromJsonAsync<Guid>();
            (await a.PutAsJsonAsync("/api/v1/scheduling/services", new { itemId = serviceA, durationMinutes = 30, bufferMinutes = 0, depositPercent = 0m, onlineBooking = true })).EnsureSuccessStatusCode();
            var professionalA = (await (await a.PostAsJsonAsync("/api/v1/scheduling/professionals", new { name = "Profissional Segredo A", commissionPercent = 0m, hours = Enumerable.Range(0, 7).Select(d => new { day = d, start = "09:00", end = "18:00" }).ToArray() })).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
            var bookingDay = DateOnly.FromDateTime(Mawi.Modules.Scheduling.Domain.SchedulingSettings.ToLocal(DateTimeOffset.UtcNow)).AddDays(3);
            var booking = await pubA.PostAsJsonAsync("/api/v1/public/booking/appointments", new { serviceItemId = serviceA, professionalId = professionalA, startAt = Mawi.Modules.Scheduling.Domain.SchedulingSettings.FromLocal(bookingDay.ToDateTime(new TimeOnly(10, 0))), customerName = "Cliente Segredo A", customerPhone = "11977776666" });
            booking.IsSuccessStatusCode.ShouldBeTrue(await booking.Content.ReadAsStringAsync());
            var appointmentToken = (await booking.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString()!;
            var lesson = await a.PostAsJsonAsync("/api/v1/scheduling/classes", new { serviceItemId = serviceA, professionalId = professionalA, startAt = Mawi.Modules.Scheduling.Domain.SchedulingSettings.FromLocal(bookingDay.ToDateTime(new TimeOnly(7, 0))), durationMinutes = 60, capacity = 5 });
            lesson.IsSuccessStatusCode.ShouldBeTrue(await lesson.Content.ReadAsStringAsync());
            var classA = (await lesson.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("created")[0].GetProperty("id").GetGuid();

            // OS da A com orçamento enviado (F10).
            var os = await a.PostAsJsonAsync("/api/v1/service-orders", new { customerName = "Cliente Segredo A", customerPhone = "11977776666", report = "Tela quebrada segredo A" });
            os.IsSuccessStatusCode.ShouldBeTrue(await os.Content.ReadAsStringAsync());
            var osId = (await os.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
            (await a.PostAsJsonAsync($"/api/v1/service-orders/{osId}/items", new { itemId = serviceA, quantity = 1m })).EnsureSuccessStatusCode();
            var quoted = await (await a.PostAsync($"/api/v1/service-orders/{osId}/quote", null)).Content.ReadFromJsonAsync<JsonElement>();
            var quoteToken = quoted.GetProperty("quoteToken").GetString()!;
            var trackingToken = quoted.GetProperty("trackingToken").GetString()!;
            var art = (await (await Mawi.Api.IntegrationTests.Modules.FilesEndpointTests.UploadAsync(a, Mawi.Api.IntegrationTests.Modules.FilesEndpointTests.Png(200, 100), "arte.png", "image/png", "attachment")).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
            var crmCustomer = await (await a.PostAsJsonAsync("/api/v1/customers", new { type = "Individual", name = "Cliente CRM Segredo A", phone = "11977771234", allowDuplicate = true })).Content.ReadFromJsonAsync<Guid>();
            var loyaltyToken = (await a.GetFromJsonAsync<JsonElement>($"/api/v1/crm/loyalty/{crmCustomer}/ledger")).GetProperty("token").GetString()!;
            var surveyToken = (await (await a.PostAsJsonAsync("/api/v1/crm/surveys", new { customerId = crmCustomer })).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString()!;
            var proofToken = (await (await a.PostAsJsonAsync($"/api/v1/service-orders/{osId}/proofs", new { fileId = art })).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("proofs")[0].GetProperty("token").GetString()!;

            world = new PublicWorld(tenantA, hostA, hostB, storeA, storeB, itemA, itemB, cartSession, checkoutA, buyerToken, ruleA, a, foodItem, foodToken, tableToken, preorderToken, serviceA, professionalA, appointmentToken, classA, quoteToken, trackingToken, proofToken, loyaltyToken, surveyToken, photoA);
            return world;
        }
        finally
        {
            Gate.Release();
        }
    }
}
