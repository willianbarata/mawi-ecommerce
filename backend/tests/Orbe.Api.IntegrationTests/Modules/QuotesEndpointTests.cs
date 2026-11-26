using System.Net;
using System.Net.Http.Json;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Npgsql;
using Orbe.Api.IntegrationTests.Infrastructure;
using Orbe.Infrastructure.Persistence;

namespace Orbe.Api.IntegrationTests.Modules;

[Collection(ApiCollection.Name)]
public sealed class QuotesEndpointTests(ApiFixture fixture)
{
    private const string Quotes = "/api/v1/sales/quotes";

    private sealed record QuoteLine(string Name, decimal Quantity, decimal UnitPrice, decimal Total);

    private sealed record Quote(Guid Id, long Number, string Status, bool Expired, DateOnly ValidUntil, decimal Subtotal, decimal DiscountAmount, decimal Total, Guid? OrderId, List<QuoteLine> Lines);

    private sealed record OrderLine(decimal UnitPrice);

    private sealed record Order(Guid Id, string Status, decimal Total, decimal DiscountAmount, List<OrderLine> Lines);

    private sealed record Converted(Order Order, bool Repriced, decimal QuotedTotal);

    private HttpClient Owner(Guid tenant) => fixture.Factory.ClientFor(tenant, "*");

    private static async Task<Guid> Item(HttpClient c, string name, decimal price)
    {
        var r = await c.PostAsJsonAsync("/api/v1/catalog/items", new { type = "Product", name, sku = $"Q{Guid.NewGuid():N}"[..12], price, unit = "UN", trackStock = false });
        r.EnsureSuccessStatusCode();
        return await r.Content.ReadFromJsonAsync<Guid>();
    }

    private static async Task<T> Read<T>(HttpResponseMessage r, HttpStatusCode expected = HttpStatusCode.OK)
    {
        r.StatusCode.ShouldBe(expected, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<T>())!;
    }

    private async Task Expire(Guid tenant, Guid quoteId)
    {
        var cs = fixture.Factory.Services.GetRequiredService<IOptions<DatabaseOptions>>().Value.ConnectionString;
        await using var connection = new NpgsqlConnection(cs);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT set_config('app.tenant_id', @t, false); UPDATE sales.quotes SET valid_until = current_date - 1 WHERE id = @id;";
        command.Parameters.AddWithValue("t", tenant.ToString());
        command.Parameters.AddWithValue("id", quoteId);
        await command.ExecuteNonQueryAsync();
    }

    [Fact]
    public async Task CA_SAL_02_orcamento_na_validade_mantem_os_precos_ao_converter()
    {
        var tenant = Guid.CreateVersion7();
        var c = Owner(tenant);
        var sofa = await Item(c, "Sofá 3 lugares", 2000m);

        var quote = await Read<Quote>(await c.PostAsJsonAsync(Quotes, new { customerName = "Marcos", lines = new[] { new { itemId = sofa, quantity = 1 } }, discountAmount = 150m, conditions = "Entrega em 10 dias úteis. Pagamento: 50% na aprovação." }), HttpStatusCode.Created);
        quote.Number.ShouldBe(1);
        quote.Total.ShouldBe(1850m);
        quote.ValidUntil.ShouldBeGreaterThan(DateOnly.FromDateTime(DateTime.UtcNow));

        // O preço muda depois do orçamento…
        (await c.PutAsJsonAsync($"/api/v1/catalog/items/{sofa}", new { type = "Product", name = "Sofá 3 lugares", price = 2400m, unit = "UN" })).EnsureSuccessStatusCode();

        // …mas o pedido sai com o preço e o desconto do orçamento.
        var converted = await Read<Converted>(await c.PostAsJsonAsync($"{Quotes}/{quote.Id}/convert", new { channel = "Phone", serviceType = "Pickup" }));
        converted.Repriced.ShouldBeFalse();
        converted.Order.Lines.Single().UnitPrice.ShouldBe(2000m);
        converted.Order.Total.ShouldBe(1850m);
        (await c.GetFromJsonAsync<Quote>($"{Quotes}/{quote.Id}"))!.Status.ShouldBe("Converted");

        // Converter de novo é recusado.
        (await c.PostAsJsonAsync($"{Quotes}/{quote.Id}/convert", new { })).StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task CA_SAL_02_orcamento_vencido_recalcula_e_avisa()
    {
        var tenant = Guid.CreateVersion7();
        var c = Owner(tenant);
        var item = await Item(c, "Mesa de jantar", 1000m);
        var quote = await Read<Quote>(await c.PostAsJsonAsync(Quotes, new { customerName = "Paula", lines = new[] { new { itemId = item, quantity = 2 } } }), HttpStatusCode.Created);
        (await c.PutAsJsonAsync($"/api/v1/catalog/items/{item}", new { type = "Product", name = "Mesa de jantar", price = 1100m, unit = "UN" })).EnsureSuccessStatusCode();
        await Expire(tenant, quote.Id);

        (await c.GetFromJsonAsync<Quote>($"{Quotes}/{quote.Id}"))!.Expired.ShouldBeTrue();
        var converted = await Read<Converted>(await c.PostAsJsonAsync($"{Quotes}/{quote.Id}/convert", new { channel = "Phone", serviceType = "Pickup" }));
        converted.Repriced.ShouldBeTrue();
        converted.QuotedTotal.ShouldBe(2000m);
        converted.Order.Total.ShouldBe(2200m);
    }

    [Fact]
    public async Task Orcamento_gera_pdf_numeracao_propria_e_pode_ser_recusado()
    {
        var c = Owner(Guid.CreateVersion7());
        var item = await Item(c, "Instalação de ar-condicionado", 450m);
        var first = await Read<Quote>(await c.PostAsJsonAsync(Quotes, new { customerName = "Condomínio Solar", lines = new[] { new { itemId = item, quantity = 3 } } }), HttpStatusCode.Created);
        var second = await Read<Quote>(await c.PostAsJsonAsync(Quotes, new { customerName = "Outro", lines = new[] { new { itemId = item, quantity = 1 } } }), HttpStatusCode.Created);
        second.Number.ShouldBe(first.Number + 1);

        var pdf = await c.GetAsync($"{Quotes}/{first.Id}/pdf");
        pdf.StatusCode.ShouldBe(HttpStatusCode.OK);
        pdf.Content.Headers.ContentType!.MediaType.ShouldBe("application/pdf");
        Encoding.Latin1.GetString(await pdf.Content.ReadAsByteArrayAsync()).ShouldStartWith("%PDF-");

        (await Read<Quote>(await c.PostAsync($"{Quotes}/{second.Id}/reject", null))).Status.ShouldBe("Rejected");
        (await c.PutAsJsonAsync($"{Quotes}/{second.Id}", new { customerName = "Outro", lines = new[] { new { itemId = item, quantity = 2 } } })).StatusCode.ShouldBe(HttpStatusCode.Conflict);

        // Pedidos e orçamentos têm numerações separadas.
        var order = await c.PostAsJsonAsync("/api/v1/sales/orders", new { channel = "Pos", serviceType = "Counter", lines = new[] { new { itemId = item, quantity = 1 } }, place = true });
        (await order.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>()).GetProperty("number").GetInt64().ShouldBe(1);
    }
}
