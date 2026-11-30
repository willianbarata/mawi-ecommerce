using System.Net.Http.Json;
using System.Text.Json;
using Orbe.Api.IntegrationTests.Infrastructure;
using Shouldly;
using Xunit;

namespace Orbe.Api.IntegrationTests.TenantIsolation;

/// <summary>
/// Unidade ativa (F1-FE-10, docs/10 §6.2): o cabeçalho X-Establishment-Id só vale para uma unidade da própria empresa;
/// a de outra empresa (ou inexistente) é ignorada e a requisição segue sem unidade.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class EstablishmentHeaderTests(ApiFixture fixture)
{
    [Fact]
    public async Task Cabecalho_de_unidade_de_outra_empresa_e_ignorado()
    {
        var a = fixture.Factory.ClientFor(Guid.CreateVersion7(), "*");
        var b = fixture.Factory.ClientFor(Guid.CreateVersion7(), "*");
        var unitA = await Unit(a, "Unidade A");
        var unitB = await Unit(b, "Unidade B");

        (await OrderEstablishment(a, unitA)).ShouldBe(unitA);
        (await OrderEstablishment(a, unitB)).ShouldBeNull(); // unidade da empresa B
        (await OrderEstablishment(a, Guid.CreateVersion7())).ShouldBeNull(); // inexistente
    }

    private static async Task<Guid> Unit(HttpClient client, string name)
    {
        var response = await client.PostAsJsonAsync("/api/v1/org/establishments", new
        {
            name,
            address = new { zipCode = "01001-000", street = "Praça da Sé", number = "1", district = "Sé", city = "São Paulo", state = "SP" },
        });
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<Guid>();
    }

    private static async Task<Guid?> OrderEstablishment(HttpClient client, Guid header)
    {
        var item = await (await client.PostAsJsonAsync("/api/v1/catalog/items", new { type = "Product", name = "Caneta", sku = $"E{Guid.NewGuid():N}"[..12], price = 5m, unit = "UN", trackStock = false })).Content.ReadFromJsonAsync<Guid>();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/sales/orders")
        {
            Content = JsonContent.Create(new { channel = "Pos", serviceType = "Counter", lines = new[] { new { itemId = item, quantity = 1 } } }),
        };
        request.Headers.Add("X-Establishment-Id", header.ToString());
        var response = await client.SendAsync(request);
        response.EnsureSuccessStatusCode();
        var order = await response.Content.ReadFromJsonAsync<JsonElement>();
        var establishment = order.GetProperty("establishmentId");
        return establishment.ValueKind == JsonValueKind.Null ? null : establishment.GetGuid();
    }
}
