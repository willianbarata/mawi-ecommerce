using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Orbe.Api.IntegrationTests.Infrastructure;
using Orbe.Modules.Foodservice.Domain;
using Shouldly;
using Xunit;

namespace Orbe.Api.IntegrationTests.Modules;

public sealed class PreorderRulesTests
{
    [Fact]
    public void CA_FOOD_07_bolo_com_48h_nao_aceita_amanha_e_aceita_depois_de_amanha_a_partir_do_mesmo_horario()
    {
        var now = new DateTime(2026, 11, 29, 13, 0, 0);
        var today = DateOnly.FromDateTime(now);
        PreorderRules.DateAllowed(today.AddDays(1), null, now, 48).ShouldBeFalse();
        PreorderRules.DateAllowed(today.AddDays(2), new TimeOnly(12, 0), now, 48).ShouldBeFalse();
        PreorderRules.DateAllowed(today.AddDays(2), new TimeOnly(14, 0), now, 48).ShouldBeTrue();
        PreorderRules.DateAllowed(today.AddDays(2), null, now, 48).ShouldBeTrue();

        var dates = PreorderRules.AvailableDates(now, 48, 7, d => d != today.AddDays(3));
        dates.ShouldNotContain(today.AddDays(1));
        dates.ShouldContain(today.AddDays(2));
        dates.ShouldNotContain(today.AddDays(3)); // dia lotado
    }
}

[Collection(ApiCollection.Name)]
public sealed class PreorderEndpointTests(ApiFixture fixture)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static async Task<JsonElement> Ok(HttpResponseMessage r)
    {
        var body = await r.Content.ReadAsStringAsync();
        r.IsSuccessStatusCode.ShouldBeTrue(body);
        return JsonSerializer.Deserialize<JsonElement>(body, Json);
    }

    private static DateOnly Today => DateOnly.FromDateTime(FoodserviceSettings.ToLocal(DateTimeOffset.UtcNow));

    private static object Body(Guid item, DateOnly date, decimal quantity = 1m, string? time = null) => new
    {
        customerName = "Ana Festa",
        customerPhone = "(11) 98888-1111",
        readyDate = date.ToString("yyyy-MM-dd"),
        readyTime = time,
        notes = "Tema: Frozen · escrever 'Parabéns Lara'",
        items = new[] { new { clientId = Guid.NewGuid(), itemId = item, variantId = (Guid?)null, quantity, notes = (string?)null, modifiers = Array.Empty<object>() } },
    };

    [Fact]
    public async Task CA_FOOD_07_bolo_com_48h_nao_aparece_amanha_respeita_capacidade_e_confirma_com_o_sinal()
    {
        var w = await FoodSetup.CreateAsync(fixture.Factory, "confeitaria");
        var a = w.Admin;
        var bolo = await (await a.PostAsJsonAsync("/api/v1/catalog/items", new { name = "Bolo de aniversário 2 kg", type = "Product", unit = "UN", price = 180m, trackStock = false, channels = new[] { "menu" } })).Content.ReadFromJsonAsync<Guid>();
        await Ok(await a.PostAsJsonAsync("/api/v1/foodservice/preorder-products", new { itemId = bolo, leadTimeHours = 48, dailyCapacity = 2, depositPercent = 50m }));

        // Loja: amanhã não aparece; daqui a 3 dias sim.
        var pub = FoodSetup.Public(fixture.Factory, w.Host);
        var options = (await Ok(await pub.GetAsync("/api/v1/public/menu/preorders/options"))).EnumerateArray().ShouldHaveSingleItem();
        var dates = options.GetProperty("availableDates").EnumerateArray().Select(d => DateOnly.Parse(d.GetString()!)).ToList();
        dates.ShouldNotContain(Today.AddDays(1));
        dates.ShouldContain(Today.AddDays(3));

        (await pub.PostAsJsonAsync("/api/v1/public/menu/preorders", Body(bolo, Today.AddDays(1)))).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        var placed = await Ok(await pub.PostAsJsonAsync("/api/v1/public/menu/preorders", Body(bolo, Today.AddDays(3), 2)));
        placed.GetProperty("total").GetDecimal().ShouldBe(360m);
        placed.GetProperty("deposit").GetDecimal().ShouldBe(180m);
        placed.GetProperty("status").GetString().ShouldBe("AwaitingDeposit");
        var token = placed.GetProperty("token").GetString();
        (await Ok(await pub.GetAsync($"/api/v1/public/menu/preorders/{token}"))).GetProperty("customerName").GetString().ShouldBe("Ana Festa");

        // Capacidade do dia (2) esgotada: o dia some das opções e nova encomenda é recusada.
        (await pub.PostAsJsonAsync("/api/v1/public/menu/preorders", Body(bolo, Today.AddDays(3)))).StatusCode.ShouldBe(HttpStatusCode.Conflict);
        var after = (await Ok(await pub.GetAsync("/api/v1/public/menu/preorders/options")))[0].GetProperty("availableDates").EnumerateArray().Select(d => DateOnly.Parse(d.GetString()!));
        after.ShouldNotContain(Today.AddDays(3));

        // Sinal pago no painel confirma; aparece no plano de produção do dia; entrega só com saldo quitado.
        var list = await Ok(await a.GetAsync($"/api/v1/foodservice/preorders?from={Today:yyyy-MM-dd}&to={Today.AddDays(5):yyyy-MM-dd}"));
        var id = list.EnumerateArray().ShouldHaveSingleItem().GetProperty("id").GetGuid();
        (await Ok(await a.GetAsync($"/api/v1/foodservice/production-plan?date={Today.AddDays(3):yyyy-MM-dd}"))).GetProperty("items").GetArrayLength().ShouldBe(0);
        (await Ok(await a.PostAsJsonAsync($"/api/v1/foodservice/preorders/{id}/payments", new { method = "Pix", amount = 180m }))).GetProperty("status").GetString().ShouldBe("Confirmed");
        var plan = await Ok(await a.GetAsync($"/api/v1/foodservice/production-plan?date={Today.AddDays(3):yyyy-MM-dd}"));
        plan.GetProperty("items")[0].GetProperty("quantity").GetDecimal().ShouldBe(2m);

        await Ok(await a.PostAsJsonAsync($"/api/v1/foodservice/preorders/{id}/status", new { status = "Ready" }));
        (await a.PostAsJsonAsync($"/api/v1/foodservice/preorders/{id}/status", new { status = "Delivered" })).StatusCode.ShouldBe(HttpStatusCode.Conflict);
        await Ok(await a.PostAsJsonAsync($"/api/v1/foodservice/preorders/{id}/payments", new { method = "Cash", amount = 180m }));
        (await Ok(await a.PostAsJsonAsync($"/api/v1/foodservice/preorders/{id}/status", new { status = "Delivered" }))).GetProperty("status").GetString().ShouldBe("Delivered");
    }

    [Fact]
    public async Task Encomenda_so_aceita_itens_de_encomenda()
    {
        var w = await FoodSetup.CreateAsync(fixture.Factory, "confeitaria2");
        (await FoodSetup.Public(fixture.Factory, w.Host).PostAsJsonAsync("/api/v1/public/menu/preorders", Body(w.Lanche, Today.AddDays(5))))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }
}
