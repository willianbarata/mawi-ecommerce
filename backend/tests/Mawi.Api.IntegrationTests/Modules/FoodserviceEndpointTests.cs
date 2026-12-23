using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Mawi.Api.IntegrationTests.Infrastructure;
using Mawi.Infrastructure.Outbox;
using Mawi.Modules.Foodservice.Infrastructure;
using Mawi.Modules.Payments.Infrastructure;
using Shouldly;
using Xunit;

namespace Mawi.Api.IntegrationTests.Modules;

/// <summary>Pizzaria de teste com cardápio digital, pizza por tamanho, áreas por raio e entregador.</summary>
public sealed record FoodWorld(
    Guid TenantId,
    string Host,
    HttpClient Admin,
    Guid Pizza,
    Guid Broto,
    Guid Grande,
    Guid Flavors,
    Guid Calabresa,
    Guid Camarao,
    Guid Borda,
    Guid Catupiry,
    Guid Lanche,
    Guid Molhos,
    IReadOnlyList<Guid> Sauces,
    Guid Courier);

public static class FoodSetup
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static object AlwaysOpen() =>
        Enumerable.Range(0, 7).SelectMany(d => new[] { new { day = d, opens = "00:00", closes = "23:59" }, new { day = d, opens = "23:59", closes = "00:00" } }).ToArray();

    public static object Settings(string acceptance = "Manual", bool scheduling = false, decimal minimum = 0m, object? hours = null, string alertPhone = "11999990000") => new
    {
        acceptanceMode = acceptance,
        prepTimeMinMinutes = 20,
        prepTimeMaxMinutes = 30,
        deliveryEnabled = true,
        pickupEnabled = true,
        minimumOrder = minimum,
        allowScheduling = scheduling,
        maxScheduleDays = 2,
        unacceptedAlertMinutes = 3,
        onlinePixEnabled = true,
        cashOnDeliveryEnabled = true,
        cardOnDeliveryEnabled = true,
        pixOnDeliveryEnabled = false,
        originLatitude = -23.55,
        originLongitude = -46.63,
        alertPhone,
        alertEmail = (string?)null,
        hours = hours ?? AlwaysOpen(),
    };

    public static async Task<FoodWorld> CreateAsync(ApiFactory factory, string prefix = "pizzaria")
    {
        var tenant = Guid.CreateVersion7();
        var admin = factory.ClientFor(tenant, "*");
        var host = $"{prefix}-{Guid.NewGuid():N}.mawi.test";
        (await admin.PutAsJsonAsync("/api/v1/storefront", new { name = "Pizzaria Teste", type = "Ecommerce", primaryDomain = host })).EnsureSuccessStatusCode();
        (await admin.PostAsync("/api/v1/storefront/publish", null)).EnsureSuccessStatusCode();
        var settings = await admin.PutAsJsonAsync("/api/v1/foodservice/settings", Settings());
        settings.IsSuccessStatusCode.ShouldBeTrue(await settings.Content.ReadAsStringAsync());

        // Pizza com tamanhos (variações) e sabores com preço por tamanho.
        var pizza = await (await admin.PostAsJsonAsync("/api/v1/catalog/items", new { name = "Pizza", type = "Product", unit = "UN", price = 0m, trackStock = false, channels = new[] { "menu" } })).Content.ReadFromJsonAsync<Guid>();
        var grid = await admin.PostAsJsonAsync($"/api/v1/catalog/items/{pizza}/grid", new { attributes = new[] { new { attribute = "Tamanho", values = new[] { "Broto", "Grande" } } } });
        grid.EnsureSuccessStatusCode();
        var variants = (await grid.Content.ReadFromJsonAsync<List<JsonElement>>(Json))!;
        Guid Variant(string label) => variants.Single(v => v.GetProperty("label").GetString()!.Contains(label, StringComparison.Ordinal)).GetProperty("id").GetGuid();
        var broto = Variant("Broto");
        var grande = Variant("Grande");

        async Task<Guid> Group(object body)
        {
            var r = await admin.PostAsJsonAsync("/api/v1/catalog/modifier-groups", body);
            r.IsSuccessStatusCode.ShouldBeTrue(await r.Content.ReadAsStringAsync());
            return await r.Content.ReadFromJsonAsync<Guid>();
        }

        var flavors = await Group(new
        {
            name = "Sabores",
            min = 1,
            max = 2,
            allowRepeat = false,
            pricing = "Highest",
            kind = "PizzaFlavors",
            variantLimits = new[] { new { variantId = broto, max = 1 }, new { variantId = grande, max = 2 } },
            options = new[]
            {
                new { id = Guid.Empty, name = "Calabresa", price = 35m, available = true, variantPrices = new[] { new { variantId = grande, price = 50m } } },
                new { id = Guid.Empty, name = "Camarão", price = 45m, available = true, variantPrices = new[] { new { variantId = grande, price = 70m } } },
            },
        });
        var borda = await Group(new { name = "Borda", min = 0, max = 1, allowRepeat = false, pricing = "Sum", options = new[] { new { id = Guid.Empty, name = "Catupiry", price = 8m, available = true } } });
        var molhos = await Group(new { name = "Escolha 2 molhos", min = 1, max = 2, allowRepeat = false, pricing = "Sum", options = Enumerable.Range(1, 3).Select(i => new { id = Guid.Empty, name = $"Molho {i}", price = 0m, available = true }).ToArray() });
        var groups = (await admin.GetFromJsonAsync<List<JsonElement>>("/api/v1/catalog/modifier-groups", Json))!;
        Guid Opt(Guid group, string name) => groups.Single(g => g.GetProperty("id").GetGuid() == group).GetProperty("options").EnumerateArray().Single(o => o.GetProperty("name").GetString() == name).GetProperty("id").GetGuid();
        var sauces = Enumerable.Range(1, 3).Select(i => Opt(molhos, $"Molho {i}")).ToList();

        var get = await admin.GetFromJsonAsync<JsonElement>($"/api/v1/catalog/items/{pizza}", Json);
        (await admin.PutAsJsonAsync($"/api/v1/catalog/items/{pizza}", new { name = "Pizza", type = "Product", unit = "UN", price = 0m, trackStock = false, channels = new[] { "menu" }, modifierGroupIds = new[] { flavors, borda } })).EnsureSuccessStatusCode();
        _ = get;
        var lanche = await (await admin.PostAsJsonAsync("/api/v1/catalog/items", new { name = "Lanche", type = "Product", unit = "UN", price = 20m, trackStock = false, channels = new[] { "menu" }, modifierGroupIds = new[] { molhos } })).Content.ReadFromJsonAsync<Guid>();

        // Faixas por raio: 0–3 km R$ 5 (10–20 min) e 3–6 km R$ 8 (20–30 min).
        (await admin.PostAsJsonAsync("/api/v1/foodservice/delivery-areas", new { name = "Até 3 km", kind = "Radius", fee = 5m, etaMinMinutes = 10, etaMaxMinutes = 20, minKm = 0m, maxKm = 3m, isActive = true, sortOrder = 0 })).EnsureSuccessStatusCode();
        (await admin.PostAsJsonAsync("/api/v1/foodservice/delivery-areas", new { name = "3 a 6 km", kind = "Radius", fee = 8m, etaMinMinutes = 20, etaMaxMinutes = 30, minKm = 3m, maxKm = 6m, isActive = true, sortOrder = 0 })).EnsureSuccessStatusCode();
        var courier = await admin.PostAsJsonAsync("/api/v1/foodservice/couriers", new { name = "João Entregador", phone = "11988887777", vehicle = "Moto", isActive = true });
        courier.EnsureSuccessStatusCode();
        var courierId = (await courier.Content.ReadFromJsonAsync<JsonElement>(Json)).GetProperty("id").GetGuid();

        return new FoodWorld(tenant, host, admin, pizza, broto, grande, flavors, Opt(flavors, "Calabresa"), Opt(flavors, "Camarão"), borda, Opt(borda, "Catupiry"), lanche, molhos, sauces, courierId);
    }

    public static HttpClient Public(ApiFactory factory, string host)
    {
        var c = factory.CreateClient();
        c.DefaultRequestHeaders.Host = host;
        return c;
    }

    /// <summary>Pizza grande meio Calabresa / meio Camarão com borda Catupiry.</summary>
    public static object HalfAndHalf(FoodWorld w) => new
    {
        itemId = w.Pizza,
        variantId = w.Grande,
        quantity = 1m,
        notes = "sem cebola",
        modifiers = new[]
        {
            new { groupId = w.Flavors, optionId = w.Calabresa, quantity = 1 },
            new { groupId = w.Flavors, optionId = w.Camarao, quantity = 1 },
            new { groupId = w.Borda, optionId = w.Catupiry, quantity = 1 },
        },
    };

    public static object Address(string cep = "04200-000") => new { postalCode = cep, street = "Rua das Flores", number = "42", complement = (string?)null, district = "Centro", city = "São Paulo", state = "SP", reference = "Portão azul" };

    public static object Order(FoodWorld w, string type = "Delivery", string payment = "CashOnDelivery", decimal? changeFor = null, string? cep = "04200-000", string? key = null) => new
    {
        type,
        lines = new[] { HalfAndHalf(w) },
        customer = new { name = "Maria Cliente", phone = "(11) 97777-6666", email = "maria@teste.com" },
        address = type == "Delivery" ? Address(cep!) : null,
        paymentMethod = payment,
        changeFor,
        couponCode = (string?)null,
        notes = "Interfone 12",
        scheduledFor = (DateTimeOffset?)null,
        idempotencyKey = key ?? $"k-{Guid.NewGuid():N}",
    };
}

[Collection(ApiCollection.Name)]
public sealed class FoodserviceEndpointTests(ApiFixture fixture)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private async Task<JsonElement> Ok(HttpResponseMessage r)
    {
        var body = await r.Content.ReadAsStringAsync();
        r.IsSuccessStatusCode.ShouldBeTrue(body);
        return JsonSerializer.Deserialize<JsonElement>(body, Json);
    }

    [Fact]
    public async Task F5_BE_01_configuracoes_com_padrao_validacao_e_pausa()
    {
        var admin = fixture.Factory.ClientFor(Guid.CreateVersion7(), "*");
        var initial = await Ok(await admin.GetAsync("/api/v1/foodservice/settings"));
        initial.GetProperty("acceptanceMode").GetString().ShouldBe("Manual");
        initial.GetProperty("hours").GetArrayLength().ShouldBe(7);

        (await admin.PutAsJsonAsync("/api/v1/foodservice/settings", new { acceptanceMode = "Manual", prepTimeMinMinutes = 50, prepTimeMaxMinutes = 30, deliveryEnabled = true, pickupEnabled = true, minimumOrder = 0m, allowScheduling = false, maxScheduleDays = 1, unacceptedAlertMinutes = 3, onlinePixEnabled = true, cashOnDeliveryEnabled = true, cardOnDeliveryEnabled = true, pixOnDeliveryEnabled = false, hours = FoodSetup.AlwaysOpen() }))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        var paused = await Ok(await admin.PutAsJsonAsync("/api/v1/foodservice/operation", new { storePaused = true, deliveryPaused = false, pauseMessage = "Voltamos às 19h", prepTimeMinMinutes = 40, prepTimeMaxMinutes = 50 }));
        paused.GetProperty("storePaused").GetBoolean().ShouldBeTrue();
        paused.GetProperty("prepTimeMaxMinutes").GetInt32().ShouldBe(50);
        paused.GetProperty("isOpenNow").GetBoolean().ShouldBeFalse();

        // Só ler pedidos não altera configurações.
        var reader = fixture.Factory.ClientFor(Guid.CreateVersion7(), "foodservice.orders.read");
        (await reader.PutAsJsonAsync("/api/v1/foodservice/settings", FoodSetup.Settings())).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await reader.PutAsJsonAsync("/api/v1/foodservice/operation", new { storePaused = false, deliveryPaused = false })).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task F5_BE_02_cardapio_publico_por_horario_e_loja_pausada_nao_aceita_pedido()
    {
        var w = await FoodSetup.CreateAsync(fixture.Factory);
        var pub = FoodSetup.Public(fixture.Factory, w.Host);

        var cat = await Ok(await w.Admin.PostAsJsonAsync("/api/v1/catalog/categories", new { name = "Café da manhã", order = 1 }));
        _ = cat;
        var categories = await w.Admin.GetFromJsonAsync<List<JsonElement>>("/api/v1/catalog/categories", Json);
        var breakfastCat = categories!.Single(c => c.GetProperty("name").GetString() == "Café da manhã").GetProperty("id").GetGuid();
        var cafe = await (await w.Admin.PostAsJsonAsync("/api/v1/catalog/items", new { name = "Café com leite", type = "Product", unit = "UN", price = 6m, trackStock = false, categoryId = breakfastCat, channels = new[] { "menu" } })).Content.ReadFromJsonAsync<Guid>();

        var menu = await Ok(await pub.GetAsync("/api/v1/public/menu"));
        menu.GetProperty("isOpen").GetBoolean().ShouldBeTrue();
        var all = menu.GetProperty("categories").EnumerateArray().SelectMany(c => c.GetProperty("items").EnumerateArray()).ToList();
        all.ShouldContain(i => i.GetProperty("id").GetGuid() == cafe);
        var pizza = all.Single(i => i.GetProperty("id").GetGuid() == w.Pizza);
        pizza.GetProperty("variants").GetArrayLength().ShouldBe(2);
        pizza.GetProperty("modifierGroups").EnumerateArray().First().GetProperty("kind").GetString().ShouldBe("PizzaFlavors");

        // Período "Café da manhã" num horário que não é agora: a categoria some do cardápio e o item não pode ser pedido.
        var local = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo"));
        var start = local.AddHours(3);
        await Ok(await w.Admin.PostAsJsonAsync("/api/v1/foodservice/menu-periods", new { name = "Café da manhã", days = new[] { (int)start.DayOfWeek }, starts = start.ToString("HH:00"), ends = start.AddHours(1).ToString("HH:00"), categoryIds = new[] { breakfastCat }, isActive = true }));
        menu = await Ok(await pub.GetAsync("/api/v1/public/menu"));
        menu.GetProperty("categories").EnumerateArray().SelectMany(c => c.GetProperty("items").EnumerateArray()).ShouldNotContain(i => i.GetProperty("id").GetGuid() == cafe);
        var preview = await pub.PostAsJsonAsync("/api/v1/public/menu/orders/preview", new { type = "Pickup", lines = new[] { new { itemId = cafe, quantity = 1m } } });
        (await preview.Content.ReadAsStringAsync()).ShouldContain("foodservice.item_unavailable");

        // RN-FOOD-02: loja pausada não aceita pedido imediato.
        await Ok(await w.Admin.PutAsJsonAsync("/api/v1/foodservice/operation", new { storePaused = true, deliveryPaused = false }));
        var placed = await pub.PostAsJsonAsync("/api/v1/public/menu/orders", FoodSetup.Order(w, "Pickup"));
        (await placed.Content.ReadAsStringAsync()).ShouldContain("foodservice.store_paused");
    }

    [Fact]
    public async Task CA_FOOD_01_pizza_grande_meio_calabresa_meio_camarao_custa_o_maior_mais_borda()
    {
        var w = await FoodSetup.CreateAsync(fixture.Factory);
        var pub = FoodSetup.Public(fixture.Factory, w.Host);

        var preview = await Ok(await pub.PostAsJsonAsync("/api/v1/public/menu/orders/preview", new { type = "Pickup", lines = new[] { FoodSetup.HalfAndHalf(w) } }));
        var line = preview.GetProperty("lines")[0];
        line.GetProperty("unitPrice").GetDecimal().ShouldBe(78m); // R$ 70 (Camarão grande) + R$ 8 (borda)
        line.GetProperty("options").GetString()!.ShouldContain("Calabresa");
        preview.GetProperty("total").GetDecimal().ShouldBe(78m);

        // Broto aceita só 1 sabor.
        var broto = await pub.PostAsJsonAsync("/api/v1/public/menu/orders/preview", new
        {
            type = "Pickup",
            lines = new[] { new { itemId = w.Pizza, variantId = w.Broto, quantity = 1m, modifiers = new[] { new { groupId = w.Flavors, optionId = w.Calabresa, quantity = 1 }, new { groupId = w.Flavors, optionId = w.Camarao, quantity = 1 } } } },
        });
        broto.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        // O pedido em Vendas tem o mesmo valor calculado no servidor.
        var placed = await Ok(await pub.PostAsJsonAsync("/api/v1/public/menu/orders", FoodSetup.Order(w, "Pickup", "CardOnDelivery")));
        placed.GetProperty("total").GetDecimal().ShouldBe(78m);
    }

    [Fact]
    public async Task CA_FOOD_02_escolha_2_molhos_impede_0_ou_3()
    {
        var w = await FoodSetup.CreateAsync(fixture.Factory);
        var pub = FoodSetup.Public(fixture.Factory, w.Host);
        Task<HttpResponseMessage> Preview(IEnumerable<Guid> sauces) => pub.PostAsJsonAsync("/api/v1/public/menu/orders/preview", new
        {
            type = "Pickup",
            lines = new[] { new { itemId = w.Lanche, quantity = 1m, modifiers = sauces.Select(s => new { groupId = w.Molhos, optionId = s, quantity = 1 }).ToArray() } },
        });

        (await Preview([])).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Preview(w.Sauces)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Preview(w.Sauces.Take(2))).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await Preview(w.Sauces.Take(1))).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task CA_FOOD_06_endereco_a_4_2_km_cobra_8_e_tempo_da_faixa()
    {
        var w = await FoodSetup.CreateAsync(fixture.Factory);
        var pub = FoodSetup.Public(fixture.Factory, w.Host);

        var fee = await Ok(await pub.PostAsJsonAsync("/api/v1/public/delivery/fee", new { address = FoodSetup.Address("04200-000") }));
        fee.GetProperty("deliverable").GetBoolean().ShouldBeTrue();
        fee.GetProperty("fee").GetDecimal().ShouldBe(8m);
        fee.GetProperty("etaMinMinutes").GetInt32().ShouldBe(20);
        fee.GetProperty("etaMaxMinutes").GetInt32().ShouldBe(30);
        fee.GetProperty("distanceKm").GetDouble().ShouldBe(4.2, 0.05);

        var near = await Ok(await pub.PostAsJsonAsync("/api/v1/public/delivery/fee", new { address = FoodSetup.Address("01001-000") }));
        near.GetProperty("fee").GetDecimal().ShouldBe(5m);

        // Fora das faixas: sem entrega (só retirada).
        var far = await Ok(await pub.PostAsJsonAsync("/api/v1/public/delivery/fee", new { address = FoodSetup.Address("08000-000") }));
        far.GetProperty("deliverable").GetBoolean().ShouldBeFalse();
        (await (await pub.PostAsJsonAsync("/api/v1/public/menu/orders", FoodSetup.Order(w, cep: "08000-000"))).Content.ReadAsStringAsync()).ShouldContain("foodservice.out_of_area");

        // Pedido: taxa e prazo da faixa somados ao preparo (20–30 + 20–30).
        var preview = await Ok(await pub.PostAsJsonAsync("/api/v1/public/menu/orders/preview", new { type = "Delivery", lines = new[] { FoodSetup.HalfAndHalf(w) }, address = FoodSetup.Address() }));
        preview.GetProperty("deliveryFee").GetDecimal().ShouldBe(8m);
        preview.GetProperty("etaMinMinutes").GetInt32().ShouldBe(40);
        preview.GetProperty("etaMaxMinutes").GetInt32().ShouldBe(60);
        preview.GetProperty("total").GetDecimal().ShouldBe(86m);

        // Bairro cadastrado tem prioridade sobre o raio.
        (await w.Admin.PostAsJsonAsync("/api/v1/foodservice/delivery-areas", new { name = "Centro", kind = "District", fee = 3m, etaMinMinutes = 5, etaMaxMinutes = 10, districts = new[] { "centro" }, isActive = true, sortOrder = 0 })).EnsureSuccessStatusCode();
        var district = await Ok(await pub.PostAsJsonAsync("/api/v1/public/delivery/fee", new { address = FoodSetup.Address() }));
        district.GetProperty("fee").GetDecimal().ShouldBe(3m);
        district.GetProperty("areaName").GetString().ShouldBe("Centro");
    }

    [Fact]
    public async Task CA_FOOD_03_pedido_pago_via_pix_entra_em_novos_e_segue_o_fluxo_ate_entregue()
    {
        var w = await FoodSetup.CreateAsync(fixture.Factory);
        var pub = FoodSetup.Public(fixture.Factory, w.Host);

        var placed = await Ok(await pub.PostAsJsonAsync("/api/v1/public/menu/orders", FoodSetup.Order(w, payment: "OnlinePix")));
        placed.GetProperty("status").GetString().ShouldBe("AwaitingPayment");
        placed.GetProperty("pixCode").GetString().ShouldNotBeNullOrWhiteSpace();
        placed.GetProperty("total").GetDecimal().ShouldBe(86m);
        var token = placed.GetProperty("token").GetString()!;

        // Antes de pagar não aparece em "Novos".
        (await Ok(await w.Admin.GetAsync("/api/v1/foodservice/orders"))).EnumerateArray().ShouldBeEmpty();

        // Pagamento confirmado pelo PSP (simulado) → evento → "Novos".
        var day = await Ok(await w.Admin.GetAsync("/api/v1/foodservice/orders?scope=day"));
        var chargeId = day[0].GetProperty("chargeId").GetGuid();
        await Ok(await w.Admin.PostAsync($"/api/v1/payments/charges/{chargeId}/simulate-paid", null));
        var started = DateTimeOffset.UtcNow;
        await DeliverPaymentEventsAsync();
        (DateTimeOffset.UtcNow - started).ShouldBeLessThan(TimeSpan.FromSeconds(3));

        var board = await Ok(await w.Admin.GetAsync("/api/v1/foodservice/orders"));
        var card = board.EnumerateArray().ShouldHaveSingleItem();
        card.GetProperty("status").GetString().ShouldBe("New");
        card.GetProperty("paid").GetBoolean().ShouldBeTrue();
        card.GetProperty("lines")[0].GetProperty("notes").GetString().ShouldBe("sem cebola");
        var id = card.GetProperty("id").GetGuid();

        // Painel: aceitar → pronto → entregador → saiu → entregue.
        (await Ok(await w.Admin.PostAsync($"/api/v1/foodservice/orders/{id}/accept", null))).GetProperty("status").GetString().ShouldBe("Preparing");
        await Ok(await w.Admin.PostAsync($"/api/v1/foodservice/orders/{id}/ready", null));
        (await w.Admin.PostAsync($"/api/v1/foodservice/orders/{id}/dispatch", null)).StatusCode.ShouldBe(HttpStatusCode.BadRequest); // sem entregador
        await Ok(await w.Admin.PostAsJsonAsync($"/api/v1/foodservice/orders/{id}/assign-courier", new { courierId = w.Courier }));
        await Ok(await w.Admin.PostAsync($"/api/v1/foodservice/orders/{id}/dispatch", null));

        var tracking = await Ok(await pub.GetAsync($"/api/v1/public/menu/orders/{token}"));
        tracking.GetProperty("status").GetString().ShouldBe("OutForDelivery");
        tracking.GetProperty("courierName").GetString().ShouldBe("João Entregador");
        tracking.GetProperty("estimatedTo").ValueKind.ShouldBe(JsonValueKind.String);
        tracking.ToString().ShouldNotContain("97777"); // não expõe o celular do cliente

        await Ok(await w.Admin.PostAsync($"/api/v1/foodservice/orders/{id}/complete", null));
        var sales = await Ok(await w.Admin.GetAsync($"/api/v1/sales/orders/{card.GetProperty("orderId").GetGuid()}"));
        sales.GetProperty("status").GetString().ShouldBe("Completed");
        sales.GetProperty("channel").GetString().ShouldBe("Menu");
        (await Ok(await pub.GetAsync($"/api/v1/public/menu/orders/{token}"))).GetProperty("status").GetString().ShouldBe("Completed");
    }

    [Fact]
    public async Task F5_BE_06_pagamento_na_entrega_com_troco_idempotente_e_acerto_do_entregador()
    {
        var w = await FoodSetup.CreateAsync(fixture.Factory);
        var pub = FoodSetup.Public(fixture.Factory, w.Host);

        // Troco menor que o total é recusado.
        (await (await pub.PostAsJsonAsync("/api/v1/public/menu/orders", FoodSetup.Order(w, changeFor: 50m))).Content.ReadAsStringAsync()).ShouldContain("foodservice.invalid_change");

        var key = $"k-{Guid.NewGuid():N}";
        var first = await Ok(await pub.PostAsJsonAsync("/api/v1/public/menu/orders", FoodSetup.Order(w, changeFor: 100m, key: key)));
        var again = await Ok(await pub.PostAsJsonAsync("/api/v1/public/menu/orders", FoodSetup.Order(w, changeFor: 100m, key: key)));
        again.GetProperty("token").GetString().ShouldBe(first.GetProperty("token").GetString());
        first.GetProperty("status").GetString().ShouldBe("New");

        var card = (await Ok(await w.Admin.GetAsync("/api/v1/foodservice/orders"))).EnumerateArray().ShouldHaveSingleItem();
        card.GetProperty("changeFor").GetDecimal().ShouldBe(100m);
        card.GetProperty("deliveryFee").GetDecimal().ShouldBe(8m);
        var id = card.GetProperty("id").GetGuid();
        await Ok(await w.Admin.PostAsync($"/api/v1/foodservice/orders/{id}/accept", null));
        await Ok(await w.Admin.PostAsync($"/api/v1/foodservice/orders/{id}/ready", null));
        await Ok(await w.Admin.PostAsJsonAsync($"/api/v1/foodservice/orders/{id}/assign-courier", new { courierId = w.Courier }));
        await Ok(await w.Admin.PostAsync($"/api/v1/foodservice/orders/{id}/dispatch", null));
        await Ok(await w.Admin.PostAsync($"/api/v1/foodservice/orders/{id}/complete", null));

        // Recebido em dinheiro registrado em Vendas.
        var sales = await Ok(await w.Admin.GetAsync($"/api/v1/sales/orders/{card.GetProperty("orderId").GetGuid()}"));
        sales.GetProperty("balance").GetDecimal().ShouldBe(0m);

        // Acerto: entregador devolve R$ 86 em dinheiro e fica com R$ 8 de taxa → saldo R$ 78.
        var preview = await Ok(await w.Admin.GetAsync($"/api/v1/foodservice/couriers/{w.Courier}/settlement"));
        preview.GetProperty("deliveries").GetInt32().ShouldBe(1);
        preview.GetProperty("cashCollected").GetDecimal().ShouldBe(86m);
        preview.GetProperty("balance").GetDecimal().ShouldBe(78m);
        await Ok(await w.Admin.PostAsJsonAsync($"/api/v1/foodservice/couriers/{w.Courier}/settle", new { notes = "Fim do turno" }));
        (await Ok(await w.Admin.GetAsync($"/api/v1/foodservice/couriers/{w.Courier}/settlement"))).GetProperty("deliveries").GetInt32().ShouldBe(0);
        (await w.Admin.PostAsJsonAsync($"/api/v1/foodservice/couriers/{w.Courier}/settle", new { notes = "de novo" })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Ok(await w.Admin.GetAsync("/api/v1/foodservice/courier-settlements"))).GetArrayLength().ShouldBe(1);
    }

    [Fact]
    public async Task F5_BE_07_recusa_com_motivo_aceite_automatico_e_alerta_de_pedido_sem_aceite()
    {
        var w = await FoodSetup.CreateAsync(fixture.Factory);
        var pub = FoodSetup.Public(fixture.Factory, w.Host);

        var placed = await Ok(await pub.PostAsJsonAsync("/api/v1/public/menu/orders", FoodSetup.Order(w, "Pickup", "CardOnDelivery")));
        var card = (await Ok(await w.Admin.GetAsync("/api/v1/foodservice/orders"))).EnumerateArray().ShouldHaveSingleItem();
        var id = card.GetProperty("id").GetGuid();

        // RN-FOOD-03: o serviço de alertas acha o pedido quando passa do tempo (índice global), marca e avisa o dono.
        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            scope.ServiceProvider.GetRequiredService<Mawi.Application.Abstractions.ITenantContextSetter>().SetTenant(w.TenantId);
            var db = scope.ServiceProvider.GetRequiredService<FoodserviceDbContext>();
            var pending = db.PendingAcceptances.Single(p => p.FoodOrderId == id);
            db.Entry(pending).Property(p => p.DueAt).CurrentValue = DateTimeOffset.UtcNow.AddMinutes(-1);
            await db.SaveChangesAsync();
        }

        (await UnacceptedOrdersBackgroundService.RunOnceAsync(fixture.Factory.Services.GetRequiredService<IServiceScopeFactory>(), CancellationToken.None)).ShouldBeGreaterThanOrEqualTo(1);
        var messages = await Ok(await w.Admin.GetAsync("/api/v1/notifications/messages"));
        messages.ToString().ShouldContain($"Pedido #{placed.GetProperty("number").GetInt64()}");

        (await w.Admin.PostAsJsonAsync($"/api/v1/foodservice/orders/{id}/reject", new { reason = "" })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Ok(await w.Admin.PostAsJsonAsync($"/api/v1/foodservice/orders/{id}/reject", new { reason = "Sem massa integral" }))).GetProperty("status").GetString().ShouldBe("Rejected");
        var sales = await Ok(await w.Admin.GetAsync($"/api/v1/sales/orders/{card.GetProperty("orderId").GetGuid()}"));
        sales.GetProperty("status").GetString().ShouldBe("Canceled");
        var tracking = await Ok(await pub.GetAsync($"/api/v1/public/menu/orders/{placed.GetProperty("token").GetString()}"));
        tracking.GetProperty("cancelReason").GetString().ShouldBe("Sem massa integral");

        // Aceite automático: pedido pago na entrega já vai para o preparo.
        var settings = await w.Admin.PutAsJsonAsync("/api/v1/foodservice/settings", FoodSetup.Settings("Automatic"));
        settings.EnsureSuccessStatusCode();
        var auto = await Ok(await pub.PostAsJsonAsync("/api/v1/public/menu/orders", FoodSetup.Order(w, "Pickup", "CardOnDelivery")));
        (await Ok(await pub.GetAsync($"/api/v1/public/menu/orders/{auto.GetProperty("token").GetString()}"))).GetProperty("status").GetString().ShouldBe("Preparing");
    }

    [Fact]
    public async Task F5_BE_08_entregador_ve_e_conclui_so_as_proprias_entregas()
    {
        var w = await FoodSetup.CreateAsync(fixture.Factory);
        var pub = FoodSetup.Public(fixture.Factory, w.Host);
        var userId = Guid.CreateVersion7();
        var otherUser = Guid.CreateVersion7();
        await Ok(await w.Admin.PutAsJsonAsync($"/api/v1/foodservice/couriers/{w.Courier}", new { name = "João Entregador", phone = "11988887777", vehicle = "Moto", userId, isActive = true }));
        var other = await Ok(await w.Admin.PostAsJsonAsync("/api/v1/foodservice/couriers", new { name = "Outro", phone = "11955554444", userId = otherUser, isActive = true }));

        await Ok(await pub.PostAsJsonAsync("/api/v1/public/menu/orders", FoodSetup.Order(w)));
        var id = (await Ok(await w.Admin.GetAsync("/api/v1/foodservice/orders"))).EnumerateArray().Single().GetProperty("id").GetGuid();
        await Ok(await w.Admin.PostAsync($"/api/v1/foodservice/orders/{id}/accept", null));
        await Ok(await w.Admin.PostAsync($"/api/v1/foodservice/orders/{id}/ready", null));
        await Ok(await w.Admin.PostAsJsonAsync($"/api/v1/foodservice/orders/{id}/assign-courier", new { courierId = w.Courier }));

        var courier = fixture.Factory.CreateClient();
        courier.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", ApiFactory.CreateToken(w.TenantId, userId, ["foodservice.deliveries.own"]));
        var intruder = fixture.Factory.CreateClient();
        intruder.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", ApiFactory.CreateToken(w.TenantId, otherUser, ["foodservice.deliveries.own"]));
        _ = other;

        (await Ok(await courier.GetAsync("/api/v1/foodservice/my-deliveries"))).GetArrayLength().ShouldBe(1);
        (await Ok(await intruder.GetAsync("/api/v1/foodservice/my-deliveries"))).GetArrayLength().ShouldBe(0);
        (await intruder.PostAsync($"/api/v1/foodservice/my-deliveries/{id}/dispatch", null)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await courier.GetAsync("/api/v1/foodservice/orders")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        await Ok(await courier.PostAsync($"/api/v1/foodservice/my-deliveries/{id}/dispatch", null));
        (await Ok(await courier.PostAsync($"/api/v1/foodservice/my-deliveries/{id}/complete", null))).GetProperty("status").GetString().ShouldBe("Completed");
    }

    private async Task DeliverPaymentEventsAsync()
    {
        var scopes = fixture.Factory.Services.GetRequiredService<IServiceScopeFactory>();
        await OutboxProcessor<PaymentsDbContext>.ProcessBatchAsync(scopes, NullLogger.Instance, CancellationToken.None);
    }
}
