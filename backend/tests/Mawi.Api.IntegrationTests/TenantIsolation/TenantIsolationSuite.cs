using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Mawi.Api.IntegrationTests.Infrastructure;

namespace Mawi.Api.IntegrationTests.TenantIsolation;

/// <summary>
/// Cenário de isolamento: o tenant A cria dados e o tenant B tenta ler/alterar.
/// Cada módulo registra cenários cobrindo TODOS os seus endpoints (docs/10 §6.3, camada 3).
/// </summary>
public sealed record IsolationScenario(
    string Method,
    string RoutePattern,
    Func<HttpClient, Task<string>> ArrangeAsTenantA,
    Func<HttpClient, string, Task<HttpResponseMessage>> ActAsTenantB,
    Func<HttpResponseMessage, Task> AssertBlocked);

public static class IsolationScenarios
{
    private static async Task<string> CreateTemplateItem(HttpClient a)
    {
        var response = await a.PostAsJsonAsync("/api/v1/template/items", new { name = $"Item {Guid.NewGuid():N}", price = 10m });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<Guid>()).ToString();
    }

    private static Task Is404(HttpResponseMessage r)
    {
        r.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        return Task.CompletedTask;
    }

    private static async Task ListDoesNotContain(HttpResponseMessage r, string id)
    {
        r.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await r.Content.ReadAsStringAsync()).ShouldNotContain(id);
    }

    /// <summary>Registro central. Endpoint novo sem cenário faz o teste de cobertura falhar.</summary>
    public static IReadOnlyList<IsolationScenario> All => [.. Template, .. Identity, .. Platform, .. Organization, .. Audit, .. Catalog, .. Customers, .. Inventory, .. Pricing, .. Files, .. Sales, .. Quotes, .. Payments, .. Coupons, .. PublicCatalog, .. Finance, .. Notifications, .. Storefront, .. FoodserviceIsolationScenarios.All, .. FiscalIsolationScenarios.All, .. PosIsolationScenarios.All, .. DiningIsolationScenarios.All, .. SchedulingIsolationScenarios.All, .. ServiceOrdersIsolationScenarios.All, .. CrmIsolationScenarios.All];

    private const string Ord = "/api/v1/sales/orders";

    /// <summary>Pedido colocado e pago no tenant A, do cliente "Cliente Secreto A".</summary>
    private static async Task<string> CreateOrder(HttpClient a)
    {
        var item = await CreateCatalogItem(a);
        var r = await a.PostAsJsonAsync(Ord, new { channel = "Phone", serviceType = "Takeout", customerName = "Cliente Secreto A", lines = new[] { new { itemId = Guid.Parse(item), quantity = 1 } }, place = true });
        r.EnsureSuccessStatusCode();
        var id = (await r.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>()).GetProperty("id").GetString()!;
        return id;
    }

    public static IReadOnlyList<IsolationScenario> Sales { get; } =
    [
        new("GET", $"{Ord}/", CreateOrder, (b, _) => b.GetAsync($"{Ord}?q=secreto"), r => NotContains(r, "Cliente Secreto A")),
        new("GET", "/api/v1/sales/summary", CreateOrder, (b, _) => b.GetAsync("/api/v1/sales/summary"), async r => (await r.Content.ReadAsStringAsync()).ShouldContain("\"ordersToday\":0")),
        new("GET", $"{Ord}/{{id:guid}}", CreateOrder, (b, id) => b.GetAsync($"{Ord}/{id}"), Is404),
        new("POST", $"{Ord}/", CreateCatalogItem, (b, item) => b.PostAsJsonAsync(Ord, new { channel = "Pos", serviceType = "Counter", lines = new[] { new { itemId = Guid.Parse(item), quantity = 1 } } }), async r => (await r.Content.ReadAsStringAsync()).ShouldContain("sales.item_unavailable")),
        new("PUT", $"{Ord}/{{id:guid}}", CreateOrder, (b, id) => b.PutAsJsonAsync($"{Ord}/{id}", new { channel = "Pos", serviceType = "Counter", lines = Array.Empty<object>() }), Is404),
        new("POST", $"{Ord}/{{id:guid}}/place", CreateOrder, (b, id) => b.PostAsync($"{Ord}/{id}/place", null), Is404),
        new("POST", $"{Ord}/{{id:guid}}/status", CreateOrder, (b, id) => b.PostAsJsonAsync($"{Ord}/{id}/status", new { status = "Completed" }), Is404),
        new("POST", $"{Ord}/{{id:guid}}/cancel", CreateOrder, (b, id) => b.PostAsJsonAsync($"{Ord}/{id}/cancel", new { reason = "invasão" }), Is404),
        new("POST", $"{Ord}/{{id:guid}}/payments", CreateOrder, (b, id) => b.PostAsJsonAsync($"{Ord}/{id}/payments", new { method = "Cash", amount = 1m }), Is404),
        new("POST", $"{Ord}/{{id:guid}}/returns", CreateOrder, (b, id) => b.PostAsJsonAsync($"{Ord}/{id}/returns", new { reason = "invasão", refundMethod = "Cash", lines = Array.Empty<object>() }), Is404),
        new("POST", $"{Ord}/{{id:guid}}/exchanges", CreateOrder, (b, id) => b.PostAsJsonAsync($"{Ord}/{id}/exchanges", new { reason = "invasão", returnedLines = Array.Empty<object>(), newLines = Array.Empty<object>() }), Is404),
        new("GET", $"{Ord}/{{id:guid}}/receipt", CreateOrder, (b, id) => b.GetAsync($"{Ord}/{id}/receipt"), Is404),
        new("POST", $"{Ord}/{{id:guid}}/send-whatsapp", CreateOrder, (b, id) => b.PostAsJsonAsync($"{Ord}/{id}/send-whatsapp", new { phone = "+5511999998888" }), Is404),
        new("GET", "/api/v1/sales/returns", CreateOrder, (b, _) => b.GetAsync("/api/v1/sales/returns"), async r => (await r.Content.ReadAsStringAsync()).ShouldContain("\"totalCount\":0")),
        new("GET", "/api/v1/sales/returns/{id:guid}", CreateOrder, (b, _) => b.GetAsync($"/api/v1/sales/returns/{Guid.NewGuid()}"), Is404),
        new("GET", "/api/v1/sales/customers/{customerId:guid}/store-credit", CreateOrder, (b, _) => b.GetAsync($"/api/v1/sales/customers/{Guid.NewGuid()}/store-credit"), async r => (await r.Content.ReadAsStringAsync()).ShouldContain("\"balance\":0")),
    ];

    private const string Quo = "/api/v1/sales/quotes";

    private static async Task<string> CreateQuote(HttpClient a)
    {
        var item = await CreateCatalogItem(a);
        var r = await a.PostAsJsonAsync(Quo, new { customerName = "Cliente Secreto A", lines = new[] { new { itemId = Guid.Parse(item), quantity = 1 } } });
        r.EnsureSuccessStatusCode();
        return (await r.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>()).GetProperty("id").GetString()!;
    }

    public static IReadOnlyList<IsolationScenario> Quotes { get; } =
    [
        new("GET", $"{Quo}/", CreateQuote, (b, _) => b.GetAsync($"{Quo}?q=secreto"), r => NotContains(r, "Cliente Secreto A")),
        new("GET", $"{Quo}/{{id:guid}}", CreateQuote, (b, id) => b.GetAsync($"{Quo}/{id}"), Is404),
        new("GET", $"{Quo}/{{id:guid}}/pdf", CreateQuote, (b, id) => b.GetAsync($"{Quo}/{id}/pdf"), Is404),
        new("POST", $"{Quo}/", CreateCatalogItem, (b, item) => b.PostAsJsonAsync(Quo, new { lines = new[] { new { itemId = Guid.Parse(item), quantity = 1 } } }), async r => (await r.Content.ReadAsStringAsync()).ShouldContain("sales.item_unavailable")),
        new("PUT", $"{Quo}/{{id:guid}}", CreateQuote, (b, id) => b.PutAsJsonAsync($"{Quo}/{id}", new { lines = Array.Empty<object>() }), Is404),
        new("POST", $"{Quo}/{{id:guid}}/convert", CreateQuote, (b, id) => b.PostAsJsonAsync($"{Quo}/{id}/convert", new { }), Is404),
        new("POST", $"{Quo}/{{id:guid}}/reject", CreateQuote, (b, id) => b.PostAsync($"{Quo}/{id}/reject", null), Is404),
        new("POST", $"{Quo}/{{id:guid}}/send-whatsapp", CreateQuote, (b, id) => b.PostAsJsonAsync($"{Quo}/{id}/send-whatsapp", new { phone = "+5511999998888" }), Is404),
    ];

    private const string Pay = "/api/v1/payments/charges";

    private static async Task<string> CreateCharge(HttpClient a)
    {
        var order = await CreateOrder(a);
        var r = await a.PostAsJsonAsync($"{Pay}/pix", new { orderId = Guid.Parse(order) });
        r.EnsureSuccessStatusCode();
        return (await r.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>()).GetProperty("id").GetString()!;
    }

    private static async Task<string> CreatePaymentLink(HttpClient a)
    {
        var order = await CreateOrder(a);
        var r = await a.PostAsJsonAsync("/api/v1/payments/links", new { orderId = Guid.Parse(order), title = "Link A" });
        r.EnsureSuccessStatusCode();
        return (await r.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>()).GetProperty("id").GetString()!;
    }

    private static async Task<string> StartAuthorization(HttpClient a)
    {
        var r = await a.PostAsync("/api/v1/payments/account/mercadopago/authorize", null);
        r.EnsureSuccessStatusCode();
        var url = (await r.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>()).GetProperty("url").GetString()!;
        return System.Web.HttpUtility.ParseQueryString(new Uri(url).Query)["state"]!;
    }

    private static async Task<string> ConnectAccount(HttpClient a)
    {
        (await a.PostAsJsonAsync("/api/v1/payments/account/mercadopago/connect", new { code = "conta-da-loja-a", state = await StartAuthorization(a) })).EnsureSuccessStatusCode();
        return "da-loja-a";
    }

    private static async Task AccountIsDisconnected(HttpResponseMessage r)
    {
        var body = await r.Content.ReadAsStringAsync();
        body.ShouldContain("Disconnected");
        body.ShouldNotContain("da-loja-a");
    }

    public static IReadOnlyList<IsolationScenario> Payments { get; } =
    [
        new("POST", $"{Pay}/pix", CreateOrder, (b, order) => b.PostAsJsonAsync($"{Pay}/pix", new { orderId = Guid.Parse(order) }), Is404),
        new("GET", $"{Pay}/{{id:guid}}", CreateCharge, (b, id) => b.GetAsync($"{Pay}/{id}"), Is404),
        new("POST", $"{Pay}/{{id:guid}}/simulate-paid", CreateCharge, (b, id) => b.PostAsync($"{Pay}/{id}/simulate-paid", null), Is404),
        new("POST", $"{Pay}/reconcile", CreateCharge, (b, _) => b.PostAsync($"{Pay}/reconcile", null), r => Status(r, HttpStatusCode.OK)),
        new("POST", "/api/v1/payments/links/", CreateOrder, (b, order) => b.PostAsJsonAsync("/api/v1/payments/links", new { orderId = Guid.Parse(order), title = "Link Invasor B" }), Is404),
        new("GET", "/api/v1/payments/account/", ConnectAccount, (b, _) => b.GetAsync("/api/v1/payments/account"), AccountIsDisconnected),
        new("DELETE", "/api/v1/payments/account/", ConnectAccount, (b, _) => b.DeleteAsync("/api/v1/payments/account"), AccountIsDisconnected),
        new("POST", "/api/v1/payments/account/mercadopago/authorize", ConnectAccount, (b, _) => b.PostAsync("/api/v1/payments/account/mercadopago/authorize", null), r => Status(r, HttpStatusCode.OK)),
        new("POST", "/api/v1/payments/account/mercadopago/connect", StartAuthorization, (b, state) => b.PostAsJsonAsync("/api/v1/payments/account/mercadopago/connect", new { code = "conta-invasor", state }), r => Status(r, HttpStatusCode.BadRequest)),
        new("GET", "/api/v1/payments/channels/", CreateChannelConfig, (b, _) => b.GetAsync("/api/v1/payments/channels"), r => Status(r, HttpStatusCode.OK)),
        new("GET", "/api/v1/payments/channels/{channel}", CreateChannelConfig, (b, ch) => b.GetAsync($"/api/v1/payments/channels/{ch}"), async r => (await r.Content.ReadAsStringAsync()).ShouldNotContain("7.5")),
        new("PUT", "/api/v1/payments/channels/{channel}", CreateChannelConfig, (b, ch) => b.PutAsJsonAsync($"/api/v1/payments/channels/{ch}", new { allowPix = true, pixDiscountPercent = 2m, allowCreditCard = true, maxInstallments = 12, maxInstallmentsWithoutInterest = 1, monthlyInterestRate = 0m, minInstallmentAmount = 5m, allowBoleto = false, boletoDiscountPercent = 0m, boletoDueDays = 3, allowCash = false, allowStoreCredit = true, allowCustomerCredit = false, maxCreditInstallments = 1, isActive = true }), r => Status(r, HttpStatusCode.OK)),
        new("POST", "/api/v1/payments/channels/{channel}/simulate", CreateChannelConfig, (b, ch) => b.PostAsJsonAsync($"/api/v1/payments/channels/{ch}/simulate", new { amount = 100m }), r => Status(r, HttpStatusCode.OK)),
    ];

    private static async Task<string> CreateChannelConfig(HttpClient a)
    {
        var ch = $"Ch_{Guid.NewGuid():N}"[..12];
        var r = await a.PutAsJsonAsync($"/api/v1/payments/channels/{ch}", new
        {
            allowPix = true,
            pixDiscountPercent = 7.5m,
            allowCreditCard = true,
            maxInstallments = 10,
            maxInstallmentsWithoutInterest = 3,
            monthlyInterestRate = 1.5m,
            minInstallmentAmount = 20m,
            allowBoleto = false,
            boletoDiscountPercent = 0m,
            boletoDueDays = 3,
            allowCash = false,
            allowStoreCredit = true,
            allowCustomerCredit = false,
            maxCreditInstallments = 1,
            isActive = true
        });
        r.EnsureSuccessStatusCode();
        return ch;
    }

    private const string Cup = "/api/v1/sales/coupons";

    private static async Task<string> CreateCoupon(HttpClient a)
    {
        var r = await a.PostAsJsonAsync(Cup, new { code = "SEGREDOA", kind = "Percent", value = 50m, description = "Cupom Secreto A" });
        r.EnsureSuccessStatusCode();
        return (await r.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>()).GetProperty("id").GetString()!;
    }

    public static IReadOnlyList<IsolationScenario> Coupons { get; } =
    [
        new("GET", $"{Cup}/", CreateCoupon, (b, _) => b.GetAsync(Cup), r => NotContains(r, "Cupom Secreto A")),
        new("POST", $"{Cup}/", CreateCoupon, (b, _) => b.PostAsJsonAsync(Cup, new { code = "SEGREDOA", kind = "Percent", value = 5m }), r => Status(r, HttpStatusCode.Created)),
        new("PUT", $"{Cup}/{{id:guid}}", CreateCoupon, (b, id) => b.PutAsJsonAsync($"{Cup}/{id}", new { code = "X", kind = "Percent", value = 99m }), Is404),
        new("POST", $"{Cup}/validate", CreateCoupon, (b, _) => b.PostAsJsonAsync($"{Cup}/validate", new { code = "SEGREDOA", itemsValue = 100m }), Is404),
    ];

    private const string Fin = "/api/v1/finance";

    private static async Task<string> CreateFinancialAccount(HttpClient a)
    {
        var r = await a.PostAsJsonAsync($"{Fin}/accounts", new { name = "Conta Secreta A", type = "CashBox", initialBalance = 100m, isDefault = true });
        r.EnsureSuccessStatusCode();
        return (await r.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>()).GetProperty("id").GetString()!;
    }

    private static async Task<string> CreateReceivable(HttpClient a)
    {
        var r = await a.PostAsJsonAsync($"{Fin}/receivables", new { description = "Recebível Secreto A", amount = 100m, dueDate = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(7)) });
        r.EnsureSuccessStatusCode();
        return (await r.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>()).GetProperty("id").GetString()!;
    }

    private static async Task<string> CreatePayable(HttpClient a)
    {
        var r = await a.PostAsJsonAsync($"{Fin}/payables", new { description = "Conta a Pagar Secreta A", amount = 100m, dueDate = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(7)) });
        r.EnsureSuccessStatusCode();
        return (await r.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>()).GetProperty("id").GetString()!;
    }

    private static async Task<string> CreateFinancialCategory(HttpClient a)
    {
        var r = await a.PostAsJsonAsync($"{Fin}/categories", new { name = "Categoria Secreta A", type = "Income" });
        r.EnsureSuccessStatusCode();
        return (await r.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>()).GetProperty("id").GetString()!;
    }

    public static IReadOnlyList<IsolationScenario> Finance { get; } =
    [
        new("GET", $"{Fin}/overview", CreateFinancialAccount, (b, _) => b.GetAsync($"{Fin}/overview"), async r => (await r.Content.ReadAsStringAsync()).ShouldContain("\"totalBalance\":0")),
        new("GET", $"{Fin}/accounts/", CreateFinancialAccount, (b, _) => b.GetAsync($"{Fin}/accounts"), r => NotContains(r, "Conta Secreta A")),
        new("POST", $"{Fin}/accounts/", CreateFinancialAccount, (b, _) => b.PostAsJsonAsync($"{Fin}/accounts", new { name = "Conta B", type = "CashBox", initialBalance = 0m, isDefault = false }), r => Status(r, HttpStatusCode.OK)),
        new("GET", $"{Fin}/accounts/{{id:guid}}", CreateFinancialAccount, (b, id) => b.GetAsync($"{Fin}/accounts/{id}"), Is404),
        new("PUT", $"{Fin}/accounts/{{id:guid}}", CreateFinancialAccount, (b, id) => b.PutAsJsonAsync($"{Fin}/accounts/{id}", new { name = "Invadido", isDefault = false }), Is404),
        new("GET", $"{Fin}/accounts/{{id:guid}}/statement", CreateFinancialAccount, (b, id) => b.GetAsync($"{Fin}/accounts/{id}/statement"), Is404),
        new("POST", $"{Fin}/accounts/{{id:guid}}/deposit", CreateFinancialAccount, (b, id) => b.PostAsJsonAsync($"{Fin}/accounts/{id}/deposit", new { amount = 10m, description = "teste" }), Is404),
        new("POST", $"{Fin}/accounts/{{id:guid}}/withdraw", CreateFinancialAccount, (b, id) => b.PostAsJsonAsync($"{Fin}/accounts/{id}/withdraw", new { amount = 10m, description = "teste" }), Is404),

        new("GET", $"{Fin}/receivables/", CreateReceivable, (b, _) => b.GetAsync($"{Fin}/receivables"), async r => (await r.Content.ReadAsStringAsync()).ShouldContain("\"totalCount\":0")),
        new("POST", $"{Fin}/receivables/", CreateReceivable, (b, _) => b.PostAsJsonAsync($"{Fin}/receivables", new { description = "Rec B", amount = 50m, dueDate = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(5)) }), r => Status(r, HttpStatusCode.OK)),
        new("GET", $"{Fin}/receivables/{{id:guid}}", CreateReceivable, (b, id) => b.GetAsync($"{Fin}/receivables/{id}"), Is404),
        new("POST", $"{Fin}/receivables/{{id:guid}}/receive", CreateReceivable, (b, id) => b.PostAsJsonAsync($"{Fin}/receivables/{id}/receive", new { amount = 50m, accountId = Guid.NewGuid() }), Is404),
        new("POST", $"{Fin}/receivables/{{id:guid}}/cancel", CreateReceivable, (b, id) => b.PostAsJsonAsync($"{Fin}/receivables/{id}/cancel", new { reason = "teste" }), Is404),

        new("GET", $"{Fin}/payables/", CreatePayable, (b, _) => b.GetAsync($"{Fin}/payables"), async r => (await r.Content.ReadAsStringAsync()).ShouldContain("\"totalCount\":0")),
        new("POST", $"{Fin}/payables/", CreatePayable, (b, _) => b.PostAsJsonAsync($"{Fin}/payables", new { description = "Pay B", amount = 50m, dueDate = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(5)) }), r => Status(r, HttpStatusCode.OK)),
        new("GET", $"{Fin}/payables/{{id:guid}}", CreatePayable, (b, id) => b.GetAsync($"{Fin}/payables/{id}"), Is404),
        new("POST", $"{Fin}/payables/{{id:guid}}/pay", CreatePayable, (b, id) => b.PostAsJsonAsync($"{Fin}/payables/{id}/pay", new { amount = 50m, accountId = Guid.NewGuid() }), Is404),
        new("POST", $"{Fin}/payables/{{id:guid}}/cancel", CreatePayable, (b, id) => b.PostAsJsonAsync($"{Fin}/payables/{id}/cancel", new { reason = "teste" }), Is404),

        new("GET", $"{Fin}/categories/", CreateFinancialCategory, (b, _) => b.GetAsync($"{Fin}/categories"), r => NotContains(r, "Categoria Secreta A")),
        new("POST", $"{Fin}/categories/", CreateFinancialCategory, (b, _) => b.PostAsJsonAsync($"{Fin}/categories", new { name = "Cat B", type = "Income" }), r => Status(r, HttpStatusCode.OK)),
    ];

    private const string Notif = "/api/v1/notifications";

    private static async Task<string> CreateNotificationMessage(HttpClient a)
    {
        var r = await a.PostAsJsonAsync($"{Notif}/messages/send", new
        {
            channel = "Email",
            recipient = "secreto@a.com",
            subject = "Segredo A",
            body = "Mensagem secreta do tenant A"
        });
        r.EnsureSuccessStatusCode();
        return (await r.Content.ReadFromJsonAsync<Guid>()).ToString();
    }

    private static async Task<string> CreateNotificationTemplate(HttpClient a)
    {
        var code = $"tpl_{Guid.NewGuid():N}"[..12];
        var r = await a.PutAsJsonAsync($"{Notif}/templates/WhatsApp/{code}", new
        {
            subject = "Modelo Secreto A",
            body = "Olá {{nome}}, pedido aprovado!",
            isActive = true
        });
        r.EnsureSuccessStatusCode();
        return code;
    }

    public static IReadOnlyList<IsolationScenario> Notifications { get; } =
    [
        new("POST", $"{Notif}/messages/send", CreateNotificationMessage, (b, _) => b.PostAsJsonAsync($"{Notif}/messages/send", new { channel = "Email", recipient = "b@b.com", subject = "B", body = "Msg B" }), r => Status(r, HttpStatusCode.OK)),
        new("GET", $"{Notif}/messages", CreateNotificationMessage, (b, _) => b.GetAsync($"{Notif}/messages"), r => NotContains(r, "secreto@a.com")),
        new("POST", $"{Notif}/messages/process-queue", CreateNotificationMessage, (b, _) => b.PostAsync($"{Notif}/messages/process-queue", null), r => Status(r, HttpStatusCode.OK)),
        new("GET", $"{Notif}/templates", CreateNotificationTemplate, (b, _) => b.GetAsync($"{Notif}/templates"), r => NotContains(r, "Modelo Secreto A")),
        new("GET", $"{Notif}/templates/{{channel}}/{{code}}", CreateNotificationTemplate, (b, code) => b.GetAsync($"{Notif}/templates/WhatsApp/{code}"), Is404),
        new("PUT", $"{Notif}/templates/{{channel}}/{{code}}", CreateNotificationTemplate, (b, _) => b.PutAsJsonAsync($"{Notif}/templates/WhatsApp/tpl_b", new { subject = "B", body = "Body B", isActive = true }), r => Status(r, HttpStatusCode.OK)),
        new("GET", $"{Notif}/preferences", _ => Task.FromResult(string.Empty), (b, _) => b.GetAsync($"{Notif}/preferences"), r => Status(r, HttpStatusCode.OK)),
        new("PUT", $"{Notif}/preferences", _ => Task.FromResult(string.Empty), (b, _) => b.PutAsJsonAsync($"{Notif}/preferences", new { quietHoursStart = "22:00", quietHoursEnd = "07:00", whatsAppEnabled = true, emailEnabled = true }), r => Status(r, HttpStatusCode.OK)),
    ];

    private const string Stf = "/api/v1/storefront";
    private const string Eco = "/api/v1/ecommerce";

    private static async Task<string> CreateShippingRule(HttpClient a)
    {
        var sfId = await CreateStorefront(a);
        var r = await a.PostAsJsonAsync($"{Eco}/shipping/rules", new
        {
            storefrontId = Guid.Parse(sfId),
            name = "Sedex Expresso",
            type = "PostalCodeRange",
            price = 25.50m,
            estimatedDays = 3,
            startPostalCode = "01000-000",
            endPostalCode = "09999-999"
        });
        r.EnsureSuccessStatusCode();
        var body = await r.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
        return body.GetProperty("id").GetString()!;
    }

    private static async Task<string> CreateStorefront(HttpClient a)
    {
        var domain = $"loja-{Guid.NewGuid():N}.mawi.test";
        var r = await a.PutAsJsonAsync(Stf, new { name = "Loja Secreta A", type = "Ecommerce", primaryDomain = domain });
        r.EnsureSuccessStatusCode();
        var id = (await r.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>()).GetProperty("id").GetString()!;
        return id;
    }

    private static async Task<string> CreateStorefrontPage(HttpClient a)
    {
        await CreateStorefront(a);
        var r = await a.PostAsJsonAsync($"{Stf}/pages", new { slug = $"sobre-{Guid.NewGuid():N}", title = "Sobre Secreto A", isPublished = true, blocks = Array.Empty<object>() });
        r.EnsureSuccessStatusCode();
        var id = (await r.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>()).GetProperty("id").GetString()!;
        return id;
    }

    private static async Task<string> CreateStorefrontMenu(HttpClient a)
    {
        await CreateStorefront(a);
        var r = await a.PutAsJsonAsync($"{Stf}/menus", new { location = "Header", name = "Menu Secreto A", itemsJson = "[]" });
        r.EnsureSuccessStatusCode();
        var id = (await r.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>()).GetProperty("id").GetString()!;
        return id;
    }

    private static async Task<string> CreateStorefrontBanner(HttpClient a)
    {
        await CreateStorefront(a);
        var r = await a.PostAsJsonAsync($"{Stf}/banners", new { title = "Banner Secreto A", imageUrl = "https://img.test/a.jpg", position = "Hero", sortOrder = 1, isActive = true });
        r.EnsureSuccessStatusCode();
        var id = (await r.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>()).GetProperty("id").GetString()!;
        return id;
    }

    private static async Task<string> CreateStorefrontRedirect(HttpClient a)
    {
        await CreateStorefront(a);
        var r = await a.PostAsJsonAsync($"{Stf}/redirects", new { sourcePath = $"/origem-{Guid.NewGuid():N}", targetPath = "/destino", isPermanent = true, isActive = true });
        r.EnsureSuccessStatusCode();
        var id = (await r.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>()).GetProperty("id").GetString()!;
        return id;
    }

    private static async Task<string> CreateStorefrontPolicy(HttpClient a)
    {
        await CreateStorefront(a);
        var r = await a.PutAsJsonAsync($"{Stf}/policies", new { type = "Privacy", title = "Privacidade Secreta A", content = "Conteudo A", isActive = true });
        r.EnsureSuccessStatusCode();
        var id = (await r.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>()).GetProperty("id").GetString()!;
        return id;
    }

    public static IReadOnlyList<IsolationScenario> Storefront { get; } =
    [
        new("GET", $"{Stf}/", _ => Task.FromResult(string.Empty), (b, _) => b.GetAsync($"{Stf}/"), Is404),
        new("PUT", $"{Stf}/", CreateStorefront, (b, _) => b.PutAsJsonAsync($"{Stf}/", new { name = "Loja B", type = "Ecommerce", primaryDomain = $"loja-{Guid.NewGuid():N}.mawi.test" }), r => Status(r, HttpStatusCode.OK)),
        new("POST", $"{Stf}/publish", CreateStorefront, (b, _) => b.PostAsync($"{Stf}/publish", null), Is404),
        new("POST", $"{Stf}/unpublish", CreateStorefront, (b, _) => b.PostAsync($"{Stf}/unpublish", null), Is404),
        new("POST", $"{Stf}/maintenance", CreateStorefront, (b, _) => b.PostAsJsonAsync($"{Stf}/maintenance", new { message = "Manutencao B" }), Is404),
        new("GET", $"{Stf}/theme", _ => Task.FromResult(string.Empty), (b, _) => b.GetAsync($"{Stf}/theme"), Is404),
        new("PUT", $"{Stf}/theme", CreateStorefront, (b, _) => b.PutAsJsonAsync($"{Stf}/theme", new { preset = "Modern", primaryColor = "#000", secondaryColor = "#111", accentColor = "#222", backgroundColor = "#fff", textColor = "#333", fontFamily = "Inter", borderRadius = "8px", cardStyle = "flat" }), Is404),
        new("GET", $"{Stf}/pages", CreateStorefrontPage, (b, _) => b.GetAsync($"{Stf}/pages"), r => Status(r, HttpStatusCode.OK)),
        new("GET", $"{Stf}/pages/{{id:guid}}", CreateStorefrontPage, (b, id) => b.GetAsync($"{Stf}/pages/{id}"), Is404),
        new("POST", $"{Stf}/pages", CreateStorefront, async (b, _) =>
        {
            await CreateStorefront(b);
            return await b.PostAsJsonAsync($"{Stf}/pages", new { slug = $"sobre-b-{Guid.NewGuid():N}", title = "Sobre B", isPublished = true, blocks = Array.Empty<object>() });
        }, r => Status(r, HttpStatusCode.OK)),
        new("PUT", $"{Stf}/pages/{{id:guid}}", CreateStorefrontPage, (b, id) => b.PutAsJsonAsync($"{Stf}/pages/{id}", new { slug = "sobre-b", title = "Sobre B", isPublished = true, blocks = Array.Empty<object>() }), Is404),
        new("DELETE", $"{Stf}/pages/{{id:guid}}", CreateStorefrontPage, (b, id) => b.DeleteAsync($"{Stf}/pages/{id}"), Is404),
        new("GET", $"{Stf}/menus", CreateStorefrontMenu, (b, _) => b.GetAsync($"{Stf}/menus"), r => Status(r, HttpStatusCode.OK)),
        new("PUT", $"{Stf}/menus", CreateStorefront, (b, _) => b.PutAsJsonAsync($"{Stf}/menus", new { location = "Header", name = "Menu B", itemsJson = "[]" }), Is404),
        new("DELETE", $"{Stf}/menus/{{id:guid}}", CreateStorefrontMenu, (b, id) => b.DeleteAsync($"{Stf}/menus/{id}"), Is404),
        new("GET", $"{Stf}/banners", CreateStorefrontBanner, (b, _) => b.GetAsync($"{Stf}/banners"), r => Status(r, HttpStatusCode.OK)),
        new("POST", $"{Stf}/banners", CreateStorefront, async (b, _) =>
        {
            await CreateStorefront(b);
            return await b.PostAsJsonAsync($"{Stf}/banners", new { title = "Banner B", imageUrl = "https://img.test/b.jpg", position = "Hero", sortOrder = 1, isActive = true });
        }, r => Status(r, HttpStatusCode.OK)),
        new("PUT", $"{Stf}/banners/{{id:guid}}", CreateStorefrontBanner, (b, id) => b.PutAsJsonAsync($"{Stf}/banners/{id}", new { title = "Banner B", imageUrl = "https://img.test/b.jpg", position = "Hero", sortOrder = 1, isActive = true }), Is404),
        new("DELETE", $"{Stf}/banners/{{id:guid}}", CreateStorefrontBanner, (b, id) => b.DeleteAsync($"{Stf}/banners/{id}"), Is404),
        new("GET", $"{Stf}/redirects", CreateStorefrontRedirect, (b, _) => b.GetAsync($"{Stf}/redirects"), r => Status(r, HttpStatusCode.OK)),
        new("POST", $"{Stf}/redirects", CreateStorefront, async (b, _) =>
        {
            await CreateStorefront(b);
            return await b.PostAsJsonAsync($"{Stf}/redirects", new { sourcePath = $"/origem-b-{Guid.NewGuid():N}", targetPath = "/destino", isPermanent = true, isActive = true });
        }, r => Status(r, HttpStatusCode.OK)),
        new("DELETE", $"{Stf}/redirects/{{id:guid}}", CreateStorefrontRedirect, (b, id) => b.DeleteAsync($"{Stf}/redirects/{id}"), Is404),
        new("GET", $"{Stf}/policies", CreateStorefrontPolicy, (b, _) => b.GetAsync($"{Stf}/policies"), r => Status(r, HttpStatusCode.OK)),
        new("PUT", $"{Stf}/policies", CreateStorefront, (b, _) => b.PutAsJsonAsync($"{Stf}/policies", new { type = "Privacy", title = "Privacidade B", content = "Conteudo B", isActive = true }), Is404),
        new("POST", $"{Stf}/policies/generate-defaults", CreateStorefront, (b, _) => b.PostAsJsonAsync($"{Stf}/policies/generate-defaults", new { companyName = "Empresa B" }), Is404),

        // Ecommerce (shipping rules)
        new("GET", $"{Eco}/shipping/rules/", CreateShippingRule, (b, _) => b.GetAsync($"{Eco}/shipping/rules/?storefrontId={Guid.NewGuid()}"), r => Status(r, HttpStatusCode.OK)),
        new("POST", $"{Eco}/shipping/rules/", CreateShippingRule, async (b, _) =>
        {
            var sfId = await CreateStorefront(b);
            return await b.PostAsJsonAsync($"{Eco}/shipping/rules/", new
            {
                storefrontId = Guid.Parse(sfId),
                name = "Entrega Expressa B",
                type = "PostalCodeRange",
                price = 15m,
                estimatedDays = 2,
                startPostalCode = "01000-000",
                endPostalCode = "09999-999"
            });
        }, r => Status(r, HttpStatusCode.OK)),
        new("GET", $"{Eco}/shipping/rules/{{id:guid}}", CreateShippingRule, (b, id) => b.GetAsync($"{Eco}/shipping/rules/{id}"), Is404),
        new("PUT", $"{Eco}/shipping/rules/{{id:guid}}", CreateShippingRule, (b, id) => b.PutAsJsonAsync($"{Eco}/shipping/rules/{id}", new
        {
            name = "Entrega Modificada B",
            type = "PostalCodeRange",
            price = 30m,
            estimatedDays = 4,
            startPostalCode = "01000-000",
            endPostalCode = "09999-999",
            isActive = true
        }), Is404),
        new("DELETE", $"{Eco}/shipping/rules/{{id:guid}}", CreateShippingRule, (b, id) => b.DeleteAsync($"{Eco}/shipping/rules/{id}"), Is404),

        // Checkout & Expiração (F4-BE-06)
        new("POST", $"{Eco}/checkout/expire-sessions", CreateStorefront, (b, _) => b.PostAsync($"{Eco}/checkout/expire-sessions", null), r => Status(r, HttpStatusCode.OK)),

        // Reviews (F4-BE-07)
        new("GET", $"{Eco}/reviews/", CreateStorefront, (b, _) => b.GetAsync($"{Eco}/reviews/?storefrontId={Guid.NewGuid()}"), r => Status(r, HttpStatusCode.OK)),
        new("POST", $"{Eco}/reviews/{{id:guid}}/approve", CreateStorefront, (b, _) => b.PostAsJsonAsync($"{Eco}/reviews/{Guid.NewGuid()}/approve", new { notes = "ok" }), Is404),
        new("POST", $"{Eco}/reviews/{{id:guid}}/reject", CreateStorefront, (b, _) => b.PostAsJsonAsync($"{Eco}/reviews/{Guid.NewGuid()}/reject", new { notes = "no" }), Is404),

        // Carrinhos Abandonados (F4-BE-08)
        new("GET", $"{Eco}/abandoned-carts/", CreateStorefront, (b, _) => b.GetAsync($"{Eco}/abandoned-carts/?storefrontId={Guid.NewGuid()}"), r => Status(r, HttpStatusCode.OK)),
        new("POST", $"{Eco}/abandoned-carts/process", CreateStorefront, (b, _) => b.PostAsJsonAsync($"{Eco}/abandoned-carts/process", new { storefrontId = Guid.NewGuid() }), r => Status(r, HttpStatusCode.OK)),

        // Leads Vitrine (F4-BE-10)
        new("GET", $"{Eco}/leads/", CreateStorefront, (b, _) => b.GetAsync($"{Eco}/leads/?storefrontId={Guid.NewGuid()}"), r => Status(r, HttpStatusCode.OK)),
        new("PUT", $"{Eco}/leads/{{id:guid}}/status", CreateStorefront, (b, _) => b.PutAsJsonAsync($"{Eco}/leads/{Guid.NewGuid()}/status", new { status = "Contacted" }), Is404),
    ];

    private const string PubCat = "/api/v1/public/catalog";

    /// <summary>Item do tenant A vendido na loja virtual.</summary>
    private static async Task<string> CreateOnlineItem(HttpClient a)
    {
        var r = await a.PostAsJsonAsync("/api/v1/catalog/items", new { type = "Product", name = "Segredo do A Online", price = 10m, unit = "UN", trackStock = false, channels = new[] { "ecommerce" } });
        r.EnsureSuccessStatusCode();
        return (await r.Content.ReadFromJsonAsync<Guid>()).ToString();
    }

    public static IReadOnlyList<IsolationScenario> PublicCatalog { get; } =
    [
        new("GET", $"{PubCat}/categories", CreateOnlineItem, (b, _) => b.GetAsync($"{PubCat}/categories"), r => NotContains(r, "Segredo do A")),
        new("GET", $"{PubCat}/products", CreateOnlineItem, (b, _) => b.GetAsync($"{PubCat}/products?q=segredo"), r => NotContains(r, "Segredo do A")),
        new("GET", $"{PubCat}/products/{{slugOrId}}", CreateOnlineItem, (b, id) => b.GetAsync($"{PubCat}/products/{id}"), Is404),
    ];

    private const string Inv = "/api/v1/inventory";

    private static async Task<string> Id(HttpResponseMessage r)
    {
        r.IsSuccessStatusCode.ShouldBeTrue(await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<Guid>()).ToString();
    }

    private static async Task<string> CreateStockLocation(HttpClient a) => await Id(await a.PostAsJsonAsync($"{Inv}/locations", new { name = "Depósito Secreto A", kind = "Warehouse" }));

    /// <summary>Item com saldo, lote, série e mínimo no tenant A.</summary>
    private static async Task<string> CreateStockedItem(HttpClient a)
    {
        var item = await Modules.InventoryEndpointTests.CreateProduct(a, "Item Secreto de Estoque");
        (await a.PostAsJsonAsync($"{Inv}/movements", new { itemId = item, kind = "PurchaseIn", quantity = 1, unitCost = 5m, lotNumber = "LOTESECRETO", lotExpiresOn = "2026-12-01", serials = new[] { "SERIESECRETA1" } })).EnsureSuccessStatusCode();
        (await a.PutAsJsonAsync($"{Inv}/stock/limits", new { itemId = item, minimum = 10 })).EnsureSuccessStatusCode();
        return item.ToString();
    }

    private static async Task<string> CreateSupplier(HttpClient a) => await Id(await a.PostAsJsonAsync($"{Inv}/suppliers", new { name = "Fornecedor Secreto A" }));

    private static async Task<string> ImportEntry(HttpClient a) =>
        await Id(await a.PostAsJsonAsync($"{Inv}/purchase-entries/import-xml", new { xml = Modules.InventoryEndpointTests.Xml("35261111222333000181550010000099991000099999") }));

    private static async Task<string> OpenCount(HttpClient a)
    {
        await CreateStockedItem(a);
        return await Id(await a.PostAsJsonAsync($"{Inv}/counts", new { name = "Contagem Secreta" }));
    }

    /// <summary>Lista vazia: B não enxerga nada do A (nem paginada, nem simples).</summary>
    private static async Task Empty(HttpResponseMessage r)
    {
        r.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await r.Content.ReadAsStringAsync();
        (body == "[]" || body.Contains("\"totalCount\":0", StringComparison.Ordinal)).ShouldBeTrue(body);
    }

    public static IReadOnlyList<IsolationScenario> Inventory { get; } =
    [
        new("GET", $"{Inv}/locations", CreateStockLocation, (b, _) => b.GetAsync($"{Inv}/locations?includeInactive=true"), r => NotContains(r, "Depósito Secreto A")),
        new("POST", $"{Inv}/locations", CreateStockLocation, (b, _) => b.PostAsJsonAsync($"{Inv}/locations", new { name = "Do B", kind = "Store" }), r => Status(r, HttpStatusCode.Created)),
        new("PUT", $"{Inv}/locations/{{id:guid}}", CreateStockLocation, (b, id) => b.PutAsJsonAsync($"{Inv}/locations/{id}", new { name = "Invasão", kind = "Store" }), Is404),
        new("GET", $"{Inv}/stock", CreateStockedItem, (b, id) => b.GetAsync($"{Inv}/stock?itemId={id}"), Empty),
        new("PUT", $"{Inv}/stock/limits", CreateStockedItem, (b, id) => b.PutAsJsonAsync($"{Inv}/stock/limits", new { itemId = id, minimum = 1 }), Is404),
        new("POST", $"{Inv}/movements", CreateStockedItem, (b, id) => b.PostAsJsonAsync($"{Inv}/movements", new { itemId = id, kind = "Loss", quantity = 1, reason = "Invasão" }), Is404),
        new("POST", $"{Inv}/transfers", CreateStockLocation, (b, id) => b.PostAsJsonAsync($"{Inv}/transfers", new { itemId = Guid.CreateVersion7(), fromLocationId = Guid.CreateVersion7(), toLocationId = id, quantity = 1 }), Is404),
        new("GET", $"{Inv}/kardex/{{itemId:guid}}", CreateStockedItem, (b, id) => b.GetAsync($"{Inv}/kardex/{id}"), Empty),
        new("GET", $"{Inv}/lots", CreateStockedItem, (b, id) => b.GetAsync($"{Inv}/lots?itemId={id}"), Empty),
        new("GET", $"{Inv}/serials", CreateStockedItem, (b, _) => b.GetAsync($"{Inv}/serials?q=SERIESECRETA"), Empty),
        new("GET", $"{Inv}/alerts", CreateStockedItem, (b, _) => b.GetAsync($"{Inv}/alerts?expiringInDays=365"), Empty),
        new("GET", $"{Inv}/suppliers", CreateSupplier, (b, _) => b.GetAsync($"{Inv}/suppliers?q=secreto"), r => NotContains(r, "Fornecedor Secreto A")),
        new("GET", $"{Inv}/suppliers/{{id:guid}}", CreateSupplier, (b, id) => b.GetAsync($"{Inv}/suppliers/{id}"), Is404),
        new("POST", $"{Inv}/suppliers", CreateSupplier, (b, _) => b.PostAsJsonAsync($"{Inv}/suppliers", new { name = "Fornecedor do B" }), r => Status(r, HttpStatusCode.Created)),
        new("PUT", $"{Inv}/suppliers/{{id:guid}}", CreateSupplier, (b, id) => b.PutAsJsonAsync($"{Inv}/suppliers/{id}", new { name = "Invasão" }), Is404),
        new("GET", $"{Inv}/purchase-entries", ImportEntry, (b, _) => b.GetAsync($"{Inv}/purchase-entries"), Empty),
        new("GET", $"{Inv}/purchase-entries/{{id:guid}}", ImportEntry, (b, id) => b.GetAsync($"{Inv}/purchase-entries/{id}"), Is404),
        new("POST", $"{Inv}/purchase-entries", ImportEntry, (b, _) => b.PostAsJsonAsync($"{Inv}/purchase-entries", new { freight = 0m, otherCosts = 0m, lines = Array.Empty<object>() }), r => Status(r, HttpStatusCode.Created)),

        // A mesma NF-e importada pelo A não bloqueia nem vaza para o B (chave única por tenant).
        new("POST", $"{Inv}/purchase-entries/import-xml", ImportEntry, (b, _) => b.PostAsJsonAsync($"{Inv}/purchase-entries/import-xml", new { xml = Modules.InventoryEndpointTests.Xml("35261111222333000181550010000099991000099999") }), r => Status(r, HttpStatusCode.Created)),
        new("PUT", $"{Inv}/purchase-entries/{{id:guid}}/lines/{{lineId:guid}}/link", ImportEntry, (b, id) => b.PutAsJsonAsync($"{Inv}/purchase-entries/{id}/lines/{Guid.CreateVersion7()}/link", new { itemId = Guid.CreateVersion7() }), Is404),
        new("POST", $"{Inv}/purchase-entries/{{id:guid}}/{{action:regex(^(post|cancel)$)}}", ImportEntry, (b, id) => b.PostAsync($"{Inv}/purchase-entries/{id}/cancel", null), Is404),
        new("GET", $"{Inv}/counts", OpenCount, (b, _) => b.GetAsync($"{Inv}/counts"), Empty),
        new("GET", $"{Inv}/counts/{{id:guid}}", OpenCount, (b, id) => b.GetAsync($"{Inv}/counts/{id}"), Is404),
        new("POST", $"{Inv}/counts", OpenCount, (b, _) => b.PostAsJsonAsync($"{Inv}/counts", new { name = "Do B" }), r => Status(r, HttpStatusCode.Created)),
        new("PUT", $"{Inv}/counts/{{id:guid}}/items", OpenCount, (b, id) => b.PutAsJsonAsync($"{Inv}/counts/{id}/items", new { itemId = Guid.CreateVersion7(), quantity = 1 }), Is404),
        new("POST", $"{Inv}/counts/{{id:guid}}/approve", OpenCount, (b, id) => b.PostAsync($"{Inv}/counts/{id}/approve", null), Is404),
        new("POST", $"{Inv}/counts/{{id:guid}}/cancel", OpenCount, (b, id) => b.PostAsync($"{Inv}/counts/{id}/cancel", null), Is404),
    ];

    private const string Cat = "/api/v1/catalog";

    private static async Task<string> CreatePriceList(HttpClient a)
    {
        var item = await Modules.PricingEndpointTests.Item(a, "Item Tabela Secreta", 10m);
        return await Id(await a.PostAsJsonAsync($"{Cat}/price-lists", new { name = "Tabela Secreta A", entries = new[] { new { itemId = item, minQuantity = 1m, price = 5m } } }));
    }

    private static async Task<string> CreatePromotion(HttpClient a) =>
        await Id(await a.PostAsJsonAsync($"{Cat}/promotions", new { name = "Promoção Secreta A", kind = "Percent", value = 50 }));

    /// <summary>Item com promoção de 50% no tenant A: o B cotando o mesmo id não vê o item nem a promoção.</summary>
    private static async Task<string> CreatePromotedItem(HttpClient a)
    {
        await CreatePromotion(a);
        return (await Modules.PricingEndpointTests.Item(a, "Item Promo Secreto", 10m)).ToString();
    }

    public static IReadOnlyList<IsolationScenario> Pricing { get; } =
    [
        new("GET", $"{Cat}/price-lists", CreatePriceList, (b, _) => b.GetAsync($"{Cat}/price-lists"), r => NotContains(r, "Tabela Secreta A")),
        new("GET", $"{Cat}/price-lists/{{id:guid}}", CreatePriceList, (b, id) => b.GetAsync($"{Cat}/price-lists/{id}"), Is404),
        new("POST", $"{Cat}/price-lists", CreatePriceList, (b, _) => b.PostAsJsonAsync($"{Cat}/price-lists", new { name = "Do B", entries = Array.Empty<object>() }), r => Status(r, HttpStatusCode.Created)),
        new("PUT", $"{Cat}/price-lists/{{id:guid}}", CreatePriceList, (b, id) => b.PutAsJsonAsync($"{Cat}/price-lists/{id}", new { name = "Invasão", entries = Array.Empty<object>() }), Is404),
        new("GET", $"{Cat}/promotions", CreatePromotion, (b, _) => b.GetAsync($"{Cat}/promotions"), r => NotContains(r, "Promoção Secreta A")),
        new("GET", $"{Cat}/promotions/{{id:guid}}", CreatePromotion, (b, id) => b.GetAsync($"{Cat}/promotions/{id}"), Is404),
        new("POST", $"{Cat}/promotions", CreatePromotion, (b, _) => b.PostAsJsonAsync($"{Cat}/promotions", new { name = "Do B", kind = "Percent", value = 5 }), r => Status(r, HttpStatusCode.Created)),
        new("PUT", $"{Cat}/promotions/{{id:guid}}", CreatePromotion, (b, id) => b.PutAsJsonAsync($"{Cat}/promotions/{id}", new { name = "Invasão", kind = "Percent", value = 5 }), Is404),
        new("POST", $"{Cat}/pricing/quote", CreatePromotedItem, (b, id) => b.PostAsJsonAsync($"{Cat}/pricing/quote", new { lines = new[] { new { itemId = id, quantity = 1m } } }), async r =>
        {
            r.StatusCode.ShouldBe(HttpStatusCode.OK);
            var body = await r.Content.ReadAsStringAsync();
            body.ShouldNotContain("Item Promo Secreto");
            body.ShouldNotContain("Secreta");
        }),
    ];

    private const string Fil = "/api/v1/files";

    private static async Task<string> UploadFileA(HttpClient a)
    {
        var r = await Modules.FilesEndpointTests.UploadAsync(a, Modules.FilesEndpointTests.Png(50, 50), "secreto.png", "image/png");
        r.EnsureSuccessStatusCode();
        return (await r.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>()).GetProperty("id").GetString()!;
    }

    private static async Task<string> PendingUploadA(HttpClient a) =>
        (await (await a.PostAsJsonAsync($"{Fil}/uploads", new { purpose = "logo", fileName = "a.png", contentType = "image/png", size = 100 })).Content.ReadFromJsonAsync<System.Text.Json.JsonElement>()).GetProperty("fileId").GetString()!;

    public static IReadOnlyList<IsolationScenario> Files { get; } =
    [
        new("POST", $"{Fil}/uploads", PendingUploadA, (b, _) => b.PostAsJsonAsync($"{Fil}/uploads", new { purpose = "logo", fileName = "b.png", contentType = "image/png", size = 100 }), r => Status(r, HttpStatusCode.OK)),
        new("POST", $"{Fil}/{{id:guid}}/complete", PendingUploadA, (b, id) => b.PostAsync($"{Fil}/{id}/complete", null), Is404),
        new("POST", $"{Fil}/", UploadFileA, (b, _) => Modules.FilesEndpointTests.UploadAsync(b, Modules.FilesEndpointTests.Png(20, 20), "b.png", "image/png"), r => Status(r, HttpStatusCode.Created)),
        new("GET", $"{Fil}/{{id:guid}}", UploadFileA, (b, id) => b.GetAsync($"{Fil}/{id}"), Is404),
        new("DELETE", $"{Fil}/{{id:guid}}", UploadFileA, (b, id) => b.DeleteAsync($"{Fil}/{id}"), Is404),
        new("GET", $"{Fil}/usage", UploadFileA, (b, _) => b.GetAsync($"{Fil}/usage"), async r =>
        {
            r.StatusCode.ShouldBe(HttpStatusCode.OK);
            (await r.Content.ReadAsStringAsync()).ShouldContain("\"usedBytes\":0");
        }),
    ];

    private static async Task<string> CreateCustomer(HttpClient a)
    {
        var r = await a.PostAsJsonAsync("/api/v1/customers", new { type = "Individual", name = "Cliente Secreto A", phone = "11977776666" });
        r.EnsureSuccessStatusCode();
        return (await r.Content.ReadFromJsonAsync<Guid>()).ToString();
    }

    public static IReadOnlyList<IsolationScenario> Customers { get; } =
    [
        new("GET", "/api/v1/customers/", CreateCustomer, (b, _) => b.GetAsync("/api/v1/customers?q=secreto"), r => NotContains(r, "Cliente Secreto A")),
        new("GET", "/api/v1/customers/{id:guid}", CreateCustomer, (b, id) => b.GetAsync($"/api/v1/customers/{id}"), Is404),
        new("POST", "/api/v1/customers/", CreateCustomer, (b, _) => b.PostAsJsonAsync("/api/v1/customers", new { type = "Individual", name = "Do B", phone = "11977776666" }), r => Status(r, HttpStatusCode.Created)),
        new("PUT", "/api/v1/customers/{id:guid}", CreateCustomer, (b, id) => b.PutAsJsonAsync($"/api/v1/customers/{id}", new { type = "Individual", name = "Invasão" }), Is404),
        new("POST", "/api/v1/customers/{id:guid}/{action:regex(^(activate|deactivate)$)}", CreateCustomer, (b, id) => b.PostAsync($"/api/v1/customers/{id}/deactivate", null), Is404),
        new("GET", "/api/v1/customers/{id:guid}/duplicates", CreateCustomer, (b, id) => b.GetAsync($"/api/v1/customers/{id}/duplicates"), Is404),
        new("POST", "/api/v1/customers/{id:guid}/addresses", CreateCustomer, (b, id) => b.PostAsJsonAsync($"/api/v1/customers/{id}/addresses", new { label = "X", isDefault = true, address = new { zipCode = "01001000", street = "R", number = "1", district = "D", city = "C", state = "SP" } }), Is404),
        new("DELETE", "/api/v1/customers/{id:guid}/addresses/{addressId:guid}", CreateCustomer, (b, id) => b.DeleteAsync($"/api/v1/customers/{id}/addresses/{Guid.CreateVersion7()}"), Is404),
        new("POST", "/api/v1/customers/{id:guid}/assets", CreateCustomer, (b, id) => b.PostAsJsonAsync($"/api/v1/customers/{id}/assets", new { assetType = "pet", name = "X", fields = new Dictionary<string, string>() }), Is404),
        new("PUT", "/api/v1/customers/{id:guid}/assets/{assetId:guid}", CreateCustomer, (b, id) => b.PutAsJsonAsync($"/api/v1/customers/{id}/assets/{Guid.CreateVersion7()}", new { assetType = "pet", name = "X", fields = new Dictionary<string, string>() }), Is404),
        new("POST", "/api/v1/customers/{id:guid}/consents", CreateCustomer, (b, id) => b.PostAsJsonAsync($"/api/v1/customers/{id}/consents", new { purpose = "marketing_whatsapp", granted = true }), Is404),
        new("POST", "/api/v1/customers/merge", CreateCustomer, async (b, id) =>
        {
            var own = await (await b.PostAsJsonAsync("/api/v1/customers", new { type = "Individual", name = "B" })).Content.ReadFromJsonAsync<Guid>();
            return await b.PostAsJsonAsync("/api/v1/customers/merge", new { keepId = own, removeId = Guid.Parse(id) });
        }, Is404),
        new("POST", "/api/v1/customers/{id:guid}/anonymize", CreateCustomer, (b, id) => b.PostAsync($"/api/v1/customers/{id}/anonymize", null), Is404),
        new("GET", "/api/v1/customers/{id:guid}/export", CreateCustomer, (b, id) => b.GetAsync($"/api/v1/customers/{id}/export"), Is404),
        new("POST", "/api/v1/customers/import", CreateCustomer, (b, _) => b.PostAsJsonAsync("/api/v1/customers/import", new { csv = "nome;celular\nCliente Importado B;11977776666\n", dryRun = false, allowDuplicates = false }), async r =>
        {
            r.StatusCode.ShouldBe(HttpStatusCode.OK);
            var body = await r.Content.ReadAsStringAsync();
            body.ShouldContain("\"created\":1");
            body.ShouldNotContain("Cliente Secreto A");
        }),
    ];

    private static async Task<string> CreateCatalogItem(HttpClient a)
    {
        var r = await a.PostAsJsonAsync("/api/v1/catalog/items", new { type = "Product", name = "Segredo do A", sku = $"A{Guid.NewGuid():N}"[..12], price = 10m, unit = "UN" });
        r.EnsureSuccessStatusCode();
        return (await r.Content.ReadFromJsonAsync<Guid>()).ToString();
    }

    private static async Task<string> CreateCategory(HttpClient a)
    {
        var r = await a.PostAsJsonAsync("/api/v1/catalog/categories", new { name = "Categoria A", order = 0 });
        r.EnsureSuccessStatusCode();
        return (await r.Content.ReadFromJsonAsync<Guid>()).ToString();
    }

    private static async Task<string> CreateModifierGroup(HttpClient a)
    {
        var r = await a.PostAsJsonAsync("/api/v1/catalog/modifier-groups", new { name = "Grupo A", min = 0, max = 1, allowRepeat = false, pricing = "Sum", options = new[] { new { id = Guid.Empty, name = "Opção", price = 1m, available = true } } });
        r.EnsureSuccessStatusCode();
        return (await r.Content.ReadFromJsonAsync<Guid>()).ToString();
    }

    private static async Task<string> CreateBrand(HttpClient a)
    {
        var r = await a.PostAsJsonAsync("/api/v1/catalog/brands", new { name = "Marca Secreta A" });
        r.EnsureSuccessStatusCode();
        return "Marca Secreta A";
    }

    private static async Task NotContains(HttpResponseMessage r, string text)
    {
        r.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await r.Content.ReadAsStringAsync()).ShouldNotContain(text);
    }

    public static IReadOnlyList<IsolationScenario> Catalog { get; } =
    [
        new("GET", "/api/v1/catalog/items", CreateCatalogItem, (b, _) => b.GetAsync("/api/v1/catalog/items?q=segredo"), r => NotContains(r, "Segredo do A")),
        new("GET", "/api/v1/catalog/items/{id:guid}", CreateCatalogItem, (b, id) => b.GetAsync($"/api/v1/catalog/items/{id}"), Is404),
        new("POST", "/api/v1/catalog/items", CreateCatalogItem, (b, _) => b.PostAsJsonAsync("/api/v1/catalog/items", new { type = "Product", name = "Do B", price = 1m, unit = "UN" }), r => Status(r, HttpStatusCode.Created)),
        new("PUT", "/api/v1/catalog/items/{id:guid}", CreateCatalogItem, (b, id) => b.PutAsJsonAsync($"/api/v1/catalog/items/{id}", new { type = "Product", name = "Invasão", price = 1m, unit = "UN" }), Is404),
        new("POST", "/api/v1/catalog/items/{id:guid}/{action:regex(^(activate|deactivate)$)}", CreateCatalogItem, (b, id) => b.PostAsync($"/api/v1/catalog/items/{id}/deactivate", null), Is404),
        new("POST", "/api/v1/catalog/items/{id:guid}/grid", CreateCatalogItem, (b, id) => b.PostAsJsonAsync($"/api/v1/catalog/items/{id}/grid", new { attributes = new[] { new { attribute = "T", values = new[] { "P" } } } }), Is404),
        new("PUT", "/api/v1/catalog/items/{id:guid}/variants/{variantId:guid}", CreateCatalogItem, (b, id) => b.PutAsJsonAsync($"/api/v1/catalog/items/{id}/variants/{Guid.CreateVersion7()}", new { isActive = true }), Is404),
        new("POST", "/api/v1/catalog/items/import", CreateCatalogItem, (b, _) => b.PostAsJsonAsync("/api/v1/catalog/items/import", new { csv = "nome;preco\nDo B;1\n" }), r => Status(r, HttpStatusCode.OK)),
        new("POST", "/api/v1/catalog/labels", CreateCatalogItem, (b, id) => b.PostAsJsonAsync("/api/v1/catalog/labels", new { layout = "Thermal40x25", lines = new[] { new { itemId = Guid.Parse(id), copies = 1 } } }), Is404),
        new("GET", "/api/v1/catalog/categories", CreateCategory, (b, _) => b.GetAsync("/api/v1/catalog/categories"), r => NotContains(r, "Categoria A")),
        new("POST", "/api/v1/catalog/categories", CreateCategory, (b, id) => b.PostAsJsonAsync("/api/v1/catalog/categories", new { name = "Filha invasora", parentId = Guid.Parse(id), order = 0 }), Is404),
        new("PUT", "/api/v1/catalog/categories/{id:guid}", CreateCategory, (b, id) => b.PutAsJsonAsync($"/api/v1/catalog/categories/{id}", new { name = "Invasão", order = 0, isActive = true }), Is404),
        new("GET", "/api/v1/catalog/brands", CreateBrand, (b, _) => b.GetAsync("/api/v1/catalog/brands"), r => NotContains(r, "Marca Secreta A")),
        new("POST", "/api/v1/catalog/brands", CreateBrand, (b, _) => b.PostAsJsonAsync("/api/v1/catalog/brands", new { name = "Marca B" }), r => Status(r, HttpStatusCode.OK)),
        new("GET", "/api/v1/catalog/modifier-groups", CreateModifierGroup, (b, _) => b.GetAsync("/api/v1/catalog/modifier-groups"), r => NotContains(r, "Grupo A")),
        new("POST", "/api/v1/catalog/modifier-groups", CreateModifierGroup, (b, _) => b.PostAsJsonAsync("/api/v1/catalog/modifier-groups", new { name = "Grupo B", min = 0, max = 1, allowRepeat = false, pricing = "Sum", options = new[] { new { id = Guid.Empty, name = "X", price = 1m, available = true } } }), r => Status(r, HttpStatusCode.Created)),
        new("PUT", "/api/v1/catalog/modifier-groups/{id:guid}", CreateModifierGroup, (b, id) => b.PutAsJsonAsync($"/api/v1/catalog/modifier-groups/{id}", new { name = "Invasão", min = 0, max = 1, allowRepeat = false, pricing = "Sum", options = new[] { new { id = Guid.Empty, name = "X", price = 1m, available = true } } }), Is404),
    ];

    public static IReadOnlyList<IsolationScenario> Audit { get; } =
    [
        new("GET", "/api/v1/audit/entries", _ => Task.FromResult(string.Empty), (b, _) => b.GetAsync("/api/v1/audit/entries"), async r =>
        {
            r.StatusCode.ShouldBe(HttpStatusCode.OK);
            (await r.Content.ReadAsStringAsync()).ShouldContain("\"totalCount\":0");
        }),
    ];

    private static async Task<string> CreateEstablishment(HttpClient a)
    {
        var response = await a.PostAsJsonAsync("/api/v1/org/establishments", new { name = $"Filial {Guid.NewGuid():N}"[..20] });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<Guid>()).ToString();
    }

    private static async Task<string> CreateCustomField(HttpClient a)
    {
        var response = await a.PostAsJsonAsync("/api/v1/org/custom-fields", new { target = "customer", key = $"campo_{Guid.NewGuid():N}"[..20], label = "Campo A", type = "Text", required = false, visibleToPublic = false, order = 0 });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<Guid>()).ToString();
    }

    private static async Task<string> SetBrandA(HttpClient a)
    {
        (await a.PutAsJsonAsync("/api/v1/org/settings", new { primaryColor = "#aa0000", secondaryColor = "#00aa00", fontFamily = "Poppins", radius = 16 })).EnsureSuccessStatusCode();
        return "aa0000";
    }

    public static IReadOnlyList<IsolationScenario> Organization { get; } =
    [
        new("GET", "/api/v1/org/settings", SetBrandA, (b, _) => b.GetAsync("/api/v1/org/settings"), async r => (await r.Content.ReadAsStringAsync()).ShouldNotContain("aa0000")),
        new("PUT", "/api/v1/org/settings", SetBrandA, (b, _) => b.PutAsJsonAsync("/api/v1/org/settings", new { primaryColor = "#123456", secondaryColor = "#654321", fontFamily = "Inter", radius = 8 }), r => Status(r, HttpStatusCode.OK)),
        new("GET", "/api/v1/org/establishments", CreateEstablishment, (b, _) => b.GetAsync("/api/v1/org/establishments"), r => Status(r, HttpStatusCode.OK)),
        new("POST", "/api/v1/org/establishments", CreateEstablishment, (b, _) => b.PostAsJsonAsync("/api/v1/org/establishments", new { name = "Filial B" }), r => Status(r, HttpStatusCode.Created)),
        new("PUT", "/api/v1/org/establishments/{id:guid}", CreateEstablishment, (b, id) => b.PutAsJsonAsync($"/api/v1/org/establishments/{id}", new { name = "Invasão" }), Is404),
        new("PUT", "/api/v1/org/establishments/{id:guid}/hours", CreateEstablishment, (b, id) => b.PutAsJsonAsync($"/api/v1/org/establishments/{id}/hours", new { hours = Array.Empty<object>() }), Is404),
        new("POST", "/api/v1/org/establishments/{id:guid}/{action}", CreateEstablishment, (b, id) => b.PostAsync($"/api/v1/org/establishments/{id}/pause", null), Is404),
        new("GET", "/api/v1/org/custom-fields", CreateCustomField, (b, _) => b.GetAsync("/api/v1/org/custom-fields"), r => Status(r, HttpStatusCode.OK)),
        new("POST", "/api/v1/org/custom-fields", CreateCustomField, (b, _) => b.PostAsJsonAsync("/api/v1/org/custom-fields", new { target = "customer", key = "campo_b", label = "Campo B", type = "Text", required = false, visibleToPublic = false, order = 0 }), r => Status(r, HttpStatusCode.Created)),
        new("PUT", "/api/v1/org/custom-fields/{id:guid}", CreateCustomField, (b, id) => b.PutAsJsonAsync($"/api/v1/org/custom-fields/{id}", new { target = "customer", key = "x_y", label = "Invasão", type = "Text", required = false, visibleToPublic = false, order = 0 }), Is404),
        new("GET", "/api/v1/org/asset-types", _ => Task.FromResult(string.Empty), (b, _) => b.GetAsync("/api/v1/org/asset-types"), r => Status(r, HttpStatusCode.OK)),
        new("POST", "/api/v1/org/asset-types/presets/{code}", _ => Task.FromResult(string.Empty), (b, _) => b.PostAsync("/api/v1/org/asset-types/presets/pet", null), r => Status(r, HttpStatusCode.OK)),
    ];

    /// <summary>
    /// Cenários do Platform: tabelas globais (ADR-008), sempre filtradas pelo tenant do token.
    /// O tenant B do cenário não tem cadastro: nada da conta A pode aparecer ou ser alterado.
    /// O isolamento entre duas contas reais é coberto em PlatformEndpointTests.
    /// </summary>
    public static IReadOnlyList<IsolationScenario> Platform { get; } =
    [
        new("GET", "/api/v1/platform/tenant", _ => Task.FromResult(string.Empty), (b, _) => b.GetAsync("/api/v1/platform/tenant"), Is404),
        new("POST", "/api/v1/platform/modules/{code}/enable", _ => Task.FromResult(string.Empty), (b, _) => b.PostAsync("/api/v1/platform/modules/crm/enable", null), Is404),
        new("POST", "/api/v1/platform/modules/{code}/disable", _ => Task.FromResult(string.Empty), (b, _) => b.PostAsync("/api/v1/platform/modules/crm/disable", null), Is404),
        new("POST", "/api/v1/platform/domains", _ => Task.FromResult(string.Empty), (b, _) => b.PostAsJsonAsync("/api/v1/platform/domains", new { host = "x-loja.com.br" }), Is404),
        new("POST", "/api/v1/platform/domains/{id:guid}/verify", _ => Task.FromResult(Guid.CreateVersion7().ToString()), (b, id) => b.PostAsync($"/api/v1/platform/domains/{id}/verify", null), Is404),
    ];

    public static IReadOnlyList<IsolationScenario> Template { get; } =
    [
        new("GET", "/api/v1/template/items/", CreateTemplateItem,
            (b, _) => b.GetAsync("/api/v1/template/items?pageSize=200"),
            r => Task.CompletedTask), // conteúdo verificado no teste específico abaixo
        new("GET", "/api/v1/template/items/{id:guid}", CreateTemplateItem, (b, id) => b.GetAsync($"/api/v1/template/items/{id}"), Is404),
        new("PUT", "/api/v1/template/items/{id:guid}", CreateTemplateItem, (b, id) => b.PutAsJsonAsync($"/api/v1/template/items/{id}", new { name = "Invasão", price = 1m }), Is404),
        new("DELETE", "/api/v1/template/items/{id:guid}", CreateTemplateItem, (b, id) => b.DeleteAsync($"/api/v1/template/items/{id}"), Is404),
        new("POST", "/api/v1/template/items/", CreateTemplateItem,
            (b, _) => b.PostAsJsonAsync("/api/v1/template/items", new { name = "Criado pelo B", price = 1m }),
            r =>
            {
                r.StatusCode.ShouldBe(HttpStatusCode.Created); // cria no próprio tenant B, nunca no A
                return Task.CompletedTask;
            }),
    ];

    public static Task AssertListIsolated(HttpResponseMessage r, string id) => ListDoesNotContain(r, id);

    private static async Task<string> CreateRole(HttpClient a)
    {
        var response = await a.PostAsJsonAsync("/api/v1/identity/roles", new { name = $"Papel {Guid.NewGuid():N}"[..20], permissions = new[] { "catalog.items.read" } });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<Guid>()).ToString();
    }

    private static async Task<string> CreateMember(HttpClient a)
    {
        var role = await CreateRole(a);
        var response = await a.PostAsJsonAsync("/api/v1/identity/members", new { name = "Membro A", email = $"m{Guid.NewGuid():N}@a.com", password = "Senha123", roleIds = new[] { Guid.Parse(role) } });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<Guid>()).ToString();
    }

    private static Task Status(HttpResponseMessage r, HttpStatusCode expected)
    {
        r.StatusCode.ShouldBe(expected);
        return Task.CompletedTask;
    }

    /// <summary>Cenários do módulo Identity.</summary>
    public static IReadOnlyList<IsolationScenario> Identity { get; } =
    [
        new("GET", "/api/v1/identity/members", CreateMember, (b, _) => b.GetAsync("/api/v1/identity/members"), r => Status(r, HttpStatusCode.OK)),
        new("POST", "/api/v1/identity/members", CreateMember,
            async (b, _) =>
            {
                var role = await CreateRole(b);
                return await b.PostAsJsonAsync("/api/v1/identity/members", new { name = "Membro B", email = $"m{Guid.NewGuid():N}@b.com", password = "Senha123", roleIds = new[] { Guid.Parse(role) } });
            },
            r => Status(r, HttpStatusCode.Created)),
        new("PUT", "/api/v1/identity/members/{id:guid}", CreateMember, (b, id) => b.PutAsJsonAsync($"/api/v1/identity/members/{id}", new { roleIds = Array.Empty<Guid>() }), Is404),
        new("POST", "/api/v1/identity/members/{id:guid}/suspend", CreateMember, (b, id) => b.PostAsync($"/api/v1/identity/members/{id}/suspend", null), Is404),
        new("POST", "/api/v1/identity/members/{id:guid}/activate", CreateMember, (b, id) => b.PostAsync($"/api/v1/identity/members/{id}/activate", null), Is404),
        new("GET", "/api/v1/identity/roles", CreateRole, (b, _) => b.GetAsync("/api/v1/identity/roles"), r => Status(r, HttpStatusCode.OK)),
        new("POST", "/api/v1/identity/roles", CreateRole, (b, _) => b.PostAsJsonAsync("/api/v1/identity/roles", new { name = "Papel B", permissions = new[] { "x.y.z" } }), r => Status(r, HttpStatusCode.Created)),
        new("PUT", "/api/v1/identity/roles/{id:guid}", CreateRole, (b, id) => b.PutAsJsonAsync($"/api/v1/identity/roles/{id}", new { name = "Invasão", permissions = Array.Empty<string>() }), Is404),
        new("DELETE", "/api/v1/identity/roles/{id:guid}", CreateRole, (b, id) => b.DeleteAsync($"/api/v1/identity/roles/{id}"), Is404),
        new("POST", "/api/v1/identity/step-up", _ => Task.FromResult(string.Empty), (b, _) => b.PostAsJsonAsync("/api/v1/identity/step-up", new { pin = "1234", permission = "sales.orders.cancel" }), r => Status(r, HttpStatusCode.Forbidden)),
    ];

    /// <summary>
    /// Endpoints sem dados de tenant para isolar (revisar ao adicionar):
    /// autenticação (anônima, antes de existir tenant), "me" (sempre o próprio usuário no tenant do token)
    /// e o catálogo global de permissões.
    /// </summary>
    public static readonly string[] TenantAgnosticPrefixes = [
        "/api/v1/auth/",
        "/api/v1/me/",
        "/api/v1/identity/permissions",
        "/api/v1/console/",
        "/api/v1/org/lookup/",
        "/api/v1/payments/webhooks/",
        "/api/v1/payments/links/by-slug/",
        "/api/v1/notifications/opt-out"
    ];
}

[Collection(ApiCollection.Name)]
public sealed class TenantIsolationSuite(ApiFixture fixture)
{
    public static TheoryData<string, string> Scenarios()
    {
        var data = new TheoryData<string, string>();
        foreach (var s in IsolationScenarios.All)
        {
            data.Add(s.Method, s.RoutePattern);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Scenarios))]
    public async Task Tenant_B_nao_acessa_dados_do_tenant_A(string method, string route)
    {
        var scenario = IsolationScenarios.All.Single(s => s.Method == method && s.RoutePattern == route);
        var a = fixture.Factory.ClientFor(Guid.CreateVersion7(), "*");
        var b = fixture.Factory.ClientFor(Guid.CreateVersion7(), "*");

        var id = await scenario.ArrangeAsTenantA(a);
        var response = await scenario.ActAsTenantB(b, id);
        await scenario.AssertBlocked(response);

        if (method == "GET" && !route.Contains('{', StringComparison.Ordinal) && Guid.TryParse(id, out _))
        {
            await IsolationScenarios.AssertListIsolated(response, id);
        }

        // O dado do A continua intacto e visível para o A.
        if (route.StartsWith("/api/v1/template/", StringComparison.Ordinal) && route.Contains('{', StringComparison.Ordinal))
        {
            var check = await a.GetAsync(route.Replace("{id:guid}", id, StringComparison.Ordinal));
            check.StatusCode.ShouldBe(HttpStatusCode.OK);
            (await check.Content.ReadAsStringAsync()).ShouldNotContain("Invasão");
        }
    }

    /// <summary>F0-QA-03: todo endpoint da API precisa de cenário de isolamento (ou ser público/infra).</summary>
    [Fact]
    public void Todo_endpoint_da_api_tem_cenario_de_isolamento()
    {
        var endpoints = fixture.Factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText?.StartsWith("/api/v1/", StringComparison.Ordinal) == true)
            .Where(e => e.RoutePattern.RawText?.StartsWith("/api/v1/public/", StringComparison.Ordinal) != true)
            .Where(e => !IsolationScenarios.TenantAgnosticPrefixes.Any(p => e.RoutePattern.RawText!.StartsWith(p, StringComparison.Ordinal)))
            .SelectMany(e => (e.Metadata.GetMetadata<Microsoft.AspNetCore.Routing.HttpMethodMetadata>()?.HttpMethods ?? ["*"])
                .Select(m => (Method: m, Route: e.RoutePattern.RawText!)))
            .ToList();

        endpoints.ShouldNotBeEmpty();
        var missing = endpoints
            .Where(e => !IsolationScenarios.All.Any(s => s.Method == e.Method && s.RoutePattern == e.Route))
            .Select(e => $"{e.Method} {e.Route}")
            .ToList();

        missing.ShouldBeEmpty("Endpoints sem cenário de isolamento de tenant: " + string.Join(", ", missing));
    }

    /// <summary>F0-QA-04: toda tabela com tenant_id tem RLS habilitado e forçado.</summary>
    [Fact]
    public async Task Toda_tabela_com_tenant_id_tem_rls_forcado()
    {
        // Tabelas com tenant_id que são globais por desenho (revisar ao adicionar):
        // infraestrutura (outbox, idempotência), índices de login do Identity e índices públicos (domínio da loja,
        // slug do link de pagamento, chave do agente de impressão) — só chaves e ids, lidos antes de existir tenant (ADR-008).
        string[] infrastructureTables = ["outbox_messages", "idempotency_records", "user_tenants", "refresh_tokens", "storefront_domains", "payment_link_slugs", "charge_index", "pending_acceptances", "print_agent_keys"];
        var connectionString = fixture.Factory.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<Mawi.Infrastructure.Persistence.DatabaseOptions>>().Value.ConnectionString;

        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT n.nspname || '.' || c.relname, c.relrowsecurity, c.relforcerowsecurity
            FROM pg_class c
            JOIN pg_namespace n ON n.oid = c.relnamespace
            JOIN pg_attribute a ON a.attrelid = c.oid AND a.attname = 'tenant_id' AND NOT a.attisdropped
            WHERE c.relkind = 'r' AND n.nspname NOT IN ('pg_catalog', 'information_schema')
            """;
        var tables = new List<(string Name, bool Rls, bool Forced)>();
        await using (var reader = await command.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                tables.Add((reader.GetString(0), reader.GetBoolean(1), reader.GetBoolean(2)));
            }
        }

        var business = tables.Where(t => !infrastructureTables.Contains(t.Name.Split('.')[1])).ToList();
        business.ShouldNotBeEmpty();
        var unprotected = business.Where(t => !t.Rls || !t.Forced).Select(t => t.Name).ToList();
        unprotected.ShouldBeEmpty("Tabelas sem RLS forçado: " + string.Join(", ", unprotected));

        // A política precisa ser a estrita: nada de "OR tenant vazio/nulo", que libera todas as empresas
        // para requisições anônimas e jobs sem tenant (incidente corrigido em RestoreStrictTenantRls).
        await using var policies = connection.CreateCommand();
        policies.CommandText = """
            SELECT schemaname || '.' || tablename, policyname, coalesce(qual, ''), coalesce(with_check, '')
            FROM pg_policies
            WHERE schemaname NOT IN ('pg_catalog', 'information_schema')
            """;
        var weak = new List<string>();
        await using (var reader = await policies.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                var expression = (reader.GetString(2) + " " + reader.GetString(3)).ToLowerInvariant();
                if (expression.Contains(" or ", StringComparison.Ordinal) || expression.Contains("is null", StringComparison.Ordinal))
                {
                    weak.Add($"{reader.GetString(0)} ({reader.GetString(1)})");
                }
            }
        }

        weak.ShouldBeEmpty("Políticas de RLS que liberam linhas sem tenant: " + string.Join(", ", weak));
    }
}
