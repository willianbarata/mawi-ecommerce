using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Orbe.Api.IntegrationTests.Infrastructure;
using Orbe.Infrastructure.Outbox;
using Orbe.Modules.Foodservice.Domain;
using Orbe.Modules.Sales.Infrastructure;
using Shouldly;
using Xunit;

namespace Orbe.Api.IntegrationTests.Modules;

public sealed class RecipeDomainTests
{
    [Fact]
    public void Ficha_com_perda_e_rendimento_calcula_consumo_e_custo_da_porcao()
    {
        var cheese = Guid.NewGuid();
        var dough = Guid.NewGuid();
        var recipe = Recipe.Create(Guid.NewGuid(), Guid.NewGuid(), null, 2m, null, true, [new RecipeIngredient(cheese, 0.6m, 10m), new RecipeIngredient(dough, 1m, 0m)]).Value;
        recipe.Consumption(1m).ShouldBe([(cheese, 0.33m), (dough, 0.5m)]);
        recipe.PortionCost(new Dictionary<Guid, decimal> { [cheese] = 40m, [dough] = 6m }).ShouldBe(16.20m);
        Recipe.Create(Guid.NewGuid(), cheese, null, 1m, null, true, [new RecipeIngredient(cheese, 1m, 0m)]).IsFailure.ShouldBeTrue(); // prato não é insumo de si mesmo
    }
}

[Collection(ApiCollection.Name)]
public sealed class RecipeEndpointTests(ApiFixture fixture)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static async Task<JsonElement> Ok(HttpResponseMessage r)
    {
        var body = await r.Content.ReadAsStringAsync();
        r.IsSuccessStatusCode.ShouldBeTrue(body);
        return string.IsNullOrEmpty(body) ? default : JsonSerializer.Deserialize<JsonElement>(body, Json);
    }

    [Fact]
    public async Task CA_INV_02_pizza_grande_com_300g_de_mucarela_baixa_0_300_kg_uma_unica_vez()
    {
        var w = await FoodSetup.CreateAsync(fixture.Factory, "ficha");
        var a = w.Admin;
        var cheese = await (await a.PostAsJsonAsync("/api/v1/catalog/items", new { name = "Muçarela", type = "Ingredient", unit = "KG", fractional = true, price = 0m, costPrice = 40m, trackStock = true })).Content.ReadFromJsonAsync<Guid>();
        await Ok(await a.PostAsJsonAsync("/api/v1/inventory/movements", new { itemId = cheese, kind = "InitialBalance", quantity = 5m, unitCost = 40m }));

        var recipe = await Ok(await a.PutAsJsonAsync("/api/v1/foodservice/recipes", new { itemId = w.Pizza, variantId = w.Grande, yield = 1m, notes = "Massa 35 cm", deductStock = true, ingredients = new[] { new { itemId = cheese, quantity = 0.3m, lossPercent = 0m } } }));
        recipe.GetProperty("portionCost").GetDecimal().ShouldBe(12m);

        // Mesa vende 1 pizza grande (calabresa) e fecha a conta → pedido concluído no canal Mesa.
        var area = (await Ok(await a.PostAsJsonAsync("/api/v1/foodservice/areas", new { name = "Salão", order = 0 }))).GetProperty("id").GetGuid();
        var table = (await Ok(await a.PostAsJsonAsync("/api/v1/foodservice/tables", new { areaId = area, number = "1", seats = 2 }))).GetProperty("id").GetGuid();
        await Ok(await a.PutAsJsonAsync("/api/v1/foodservice/dining/settings", new { serviceFeePercent = 0m, couvertPerPerson = 0m, approveQrOrders = false, kdsWarnMinutes = 10, kdsLateMinutes = 20 }));
        var tab = (await Ok(await a.PostAsJsonAsync("/api/v1/foodservice/tabs", new { tableId = table, people = 1 }))).GetProperty("id").GetGuid();
        var withPizza = await Ok(await a.PostAsJsonAsync($"/api/v1/foodservice/tabs/{tab}/items", new
        {
            items = new[] { new { clientId = Guid.NewGuid(), itemId = w.Pizza, variantId = (Guid?)w.Grande, quantity = 1m, notes = (string?)null, modifiers = new[] { new { groupId = w.Flavors, optionId = w.Calabresa, quantity = 1 } } } },
            send = true,
        }));
        var total = withPizza.GetProperty("bill").GetProperty("total").GetDecimal();
        await Ok(await a.PostAsJsonAsync($"/api/v1/foodservice/tabs/{tab}/payments", new { method = "Pix", amount = total }));
        await Ok(await a.PostAsync($"/api/v1/foodservice/tabs/{tab}/close", null));

        var scopes = fixture.Factory.Services.GetRequiredService<IServiceScopeFactory>();
        for (var i = 0; i < 3; i++)
        {
            await OutboxProcessor<SalesDbContext>.ProcessBatchAsync(scopes, NullLogger.Instance, CancellationToken.None);
        }

        var stock = await Ok(await a.GetAsync($"/api/v1/inventory/stock?itemId={cheese}"));
        stock.GetProperty("items")[0].GetProperty("onHand").GetDecimal().ShouldBe(4.7m);

        var today = DateOnly.FromDateTime(FoodserviceSettings.ToLocal(DateTimeOffset.UtcNow)).ToString("yyyy-MM-dd");
        var cmv = await Ok(await a.GetAsync($"/api/v1/foodservice/cmv?from={today}&to={today}"));
        cmv.GetProperty("orders").GetInt32().ShouldBe(1);
        cmv.GetProperty("cost").GetDecimal().ShouldBe(12m);
        cmv.GetProperty("revenue").GetDecimal().ShouldBe(total);
    }
}
