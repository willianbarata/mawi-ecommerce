using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Mawi.Api.IntegrationTests.Infrastructure;
using Mawi.Application.Abstractions;
using Mawi.Infrastructure.Outbox;
using Mawi.Modules.Crm.Domain;
using Mawi.Modules.Customers.Infrastructure;
using Mawi.Modules.Sales.Infrastructure;
using Shouldly;
using Xunit;

namespace Mawi.Api.IntegrationTests.Modules;

public sealed class CrmRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void CA_CRM_01_seis_compras_com_intervalo_de_30_dias_e_ultima_ha_75_dias_fica_em_risco()
    {
        var last = Now.AddDays(-75);
        var first = last.AddDays(-150); // 6 compras → 5 intervalos de 30 dias
        RfmClassifier.AverageIntervalDays(6, first, last).ShouldBe(30);
        RfmClassifier.Classify(6, first, last, 900m, Now, 500m).ShouldBe(RfmClass.AtRisk);

        // Mesmo cliente comprando em dia é Campeão (topo do gasto) ou Fiel; muito tempo sem voltar vira Perdido.
        RfmClassifier.Classify(6, Now.AddDays(-160), Now.AddDays(-10), 900m, Now, 500m).ShouldBe(RfmClass.Champion);
        RfmClassifier.Classify(6, Now.AddDays(-160), Now.AddDays(-10), 300m, Now, 500m).ShouldBe(RfmClass.Loyal);
        RfmClassifier.Classify(6, first, Now.AddDays(-130), 900m, Now, 500m).ShouldBe(RfmClass.Lost);
        RfmClassifier.Classify(1, Now.AddDays(-10), Now.AddDays(-10), 50m, Now, 500m).ShouldBe(RfmClass.New);
        RfmClassifier.ChampionThreshold([10m, 20m, 30m, 40m, 1000m]).ShouldBe(1000m);
    }

    [Fact]
    public void RN_CRM_04_estorno_proporcional_e_vencimento_consome_o_saldo_mais_antigo()
    {
        LoyaltyMath.Reversal(10m, 0m, 200m, 200m).ShouldBe(10m);
        LoyaltyMath.Reversal(10m, 0m, 50m, 200m).ShouldBe(2.5m);
        LoyaltyMath.Reversal(10m, 9m, 200m, 200m).ShouldBe(1m);

        var t = Guid.NewGuid();
        var c = Guid.NewGuid();
        var entries = new[]
        {
            new LoyaltyEntry(t, c, LoyaltyEntryKind.Earn, 10m, "antigo", Now.AddDays(-200), expiresAt: Now.AddDays(-20)),
            new LoyaltyEntry(t, c, LoyaltyEntryKind.Earn, 8m, "novo", Now.AddDays(-10), expiresAt: Now.AddDays(170)),
            new LoyaltyEntry(t, c, LoyaltyEntryKind.Redeem, -6m, "resgate", Now.AddDays(-5)),
        };
        LoyaltyMath.ToExpire(entries, Now).ShouldBe(4m); // dos 10 vencidos, 6 já foram resgatados
    }

    [Fact]
    public void RN_CRM_03_horario_de_silencio_vira_a_meia_noite()
    {
        var s = CrmSettings.CreateDefault(Guid.NewGuid());
        s.IsQuiet(22).ShouldBeTrue();
        s.IsQuiet(7).ShouldBeTrue();
        s.IsQuiet(8).ShouldBeFalse();
        s.IsQuiet(20).ShouldBeFalse();
    }
}

[Collection(ApiCollection.Name)]
public sealed class CrmTests(ApiFixture fixture)
{
    private const string S = "/api/v1/crm";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private sealed record World(Guid Tenant, string Host, HttpClient Admin);

    private static async Task<JsonElement> Ok(HttpResponseMessage r)
    {
        var body = await r.Content.ReadAsStringAsync();
        r.IsSuccessStatusCode.ShouldBeTrue(body);
        return string.IsNullOrEmpty(body) ? default : JsonSerializer.Deserialize<JsonElement>(body, Json);
    }

    private static async Task Fails(HttpResponseMessage r, HttpStatusCode status, string code)
    {
        var body = await r.Content.ReadAsStringAsync();
        r.StatusCode.ShouldBe(status, body);
        body.ShouldContain(code);
    }

    private HttpClient Public(string host)
    {
        var c = fixture.Factory.CreateClient();
        c.DefaultRequestHeaders.Host = host;
        return c;
    }

    private async Task<World> WorldAsync()
    {
        var tenant = Guid.CreateVersion7();
        var a = fixture.Factory.ClientFor(tenant, "*");
        var host = $"crm-{Guid.NewGuid():N}.mawi.test";
        (await a.PutAsJsonAsync("/api/v1/storefront", new { name = "Loja CRM", type = "Ecommerce", primaryDomain = host })).EnsureSuccessStatusCode();
        (await a.PostAsync("/api/v1/storefront/publish", null)).EnsureSuccessStatusCode();
        // Testes não dependem do relógio: sem horário de silêncio.
        await Ok(await a.PutAsJsonAsync($"{S}/settings", new { marketingIntervalDays = 3, quietStartHour = 0, quietEndHour = 0, surveyEnabled = true, surveyDelayHours = 0, surveyCooldownDays = 30, attributionDays = 7 }));
        return new World(tenant, host, a);
    }

    private async Task DrainAsync()
    {
        var scopes = fixture.Factory.Services.GetRequiredService<IServiceScopeFactory>();
        for (var i = 0; i < 40; i++)
        {
            if (await OutboxProcessor<SalesDbContext>.ProcessBatchAsync(scopes, NullLogger.Instance, CancellationToken.None) == 0)
            {
                break;
            }
        }
    }

    private static async Task<Guid> Customer(HttpClient a, string name, string phone) =>
        await (await a.PostAsJsonAsync("/api/v1/customers", new { type = "Individual", name, phone, allowDuplicate = true })).Content.ReadFromJsonAsync<Guid>();

    private static async Task<Guid> Product(HttpClient a, string name, decimal price) =>
        await (await a.PostAsJsonAsync("/api/v1/catalog/items", new { type = "Product", name, sku = $"C{Guid.NewGuid():N}"[..12], price, unit = "UN", trackStock = false })).Content.ReadFromJsonAsync<Guid>();

    private static async Task<Guid> PaidOrder(HttpClient a, Guid customer, Guid item, decimal quantity, bool complete = false)
    {
        var order = await Ok(await a.PostAsJsonAsync("/api/v1/sales/orders", new { channel = "Pos", serviceType = "Counter", customerId = customer, lines = new[] { new { itemId = item, quantity } }, place = true }));
        var id = order.GetProperty("id").GetGuid();
        await Ok(await a.PostAsJsonAsync($"/api/v1/sales/orders/{id}/payments", new { method = "Cash", amount = order.GetProperty("total").GetDecimal(), received = order.GetProperty("total").GetDecimal() }));
        if (complete)
        {
            await Ok(await a.PostAsJsonAsync($"/api/v1/sales/orders/{id}/status", new { status = "Completed" }));
        }

        return id;
    }

    private static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();

    [Fact]
    public async Task CA_CRM_02_campanha_para_500_clientes_envia_380_e_mostra_os_120_sem_consentimento()
    {
        var w = await WorldAsync();
        var csv = new StringBuilder("nome;celular\n");
        for (var i = 1; i <= 500; i++)
        {
            csv.Append($"Cliente Campanha {i:000};119{i:00000000}\n");
        }

        (await Ok(await w.Admin.PostAsJsonAsync("/api/v1/customers/import", new { csv = csv.ToString(), dryRun = false, allowDuplicates = false }))).GetProperty("created").GetInt32().ShouldBe(500);

        // Consentimento de WhatsApp registrado para 380 (o titular autorizou no balcão).
        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantContextSetter>().SetTenant(w.Tenant);
            var db = scope.ServiceProvider.GetRequiredService<CustomersDbContext>();
            var customers = await db.Customers.OrderBy(c => c.Name).Take(380).ToListAsync();
            foreach (var c in customers)
            {
                c.RecordConsent("marketing_whatsapp", true, DateTimeOffset.UtcNow, "balcao", "Aceito receber ofertas pelo WhatsApp.");
            }

            await db.SaveChangesAsync();
        }

        var segment = Id(await Ok(await w.Admin.PostAsJsonAsync($"{S}/segments", new { name = "Todos", filter = new { } })));
        (await Ok(await w.Admin.PostAsJsonAsync($"{S}/segments/preview", new { }))).GetProperty("count").GetInt32().ShouldBe(500);
        (await Ok(await w.Admin.PostAsJsonAsync($"{S}/segments/preview", new { consent = "marketing_whatsapp" }))).GetProperty("count").GetInt32().ShouldBe(380);
        var campaign = Id(await Ok(await w.Admin.PostAsJsonAsync($"{S}/campaigns", new { name = "Black Friday", segmentId = segment, channel = "WhatsApp", message = "Oi {nome}! Use o cupom {cupom}.", couponCode = "black10" })));

        var sent = await Ok(await w.Admin.PostAsJsonAsync($"{S}/campaigns/{campaign}/schedule", new { at = (DateTimeOffset?)null }));
        sent.GetProperty("status").GetString().ShouldBe("Sent");
        sent.GetProperty("targeted").GetInt32().ShouldBe(500);
        sent.GetProperty("sent").GetInt32().ShouldBe(380);
        sent.GetProperty("excluded").GetInt32().ShouldBe(120);

        var metrics = await Ok(await w.Admin.GetAsync($"{S}/campaigns/{campaign}/metrics"));
        var reason = metrics.GetProperty("reasons").EnumerateArray().Single();
        reason.GetProperty("reason").GetString().ShouldBe("Sem consentimento para WhatsApp");
        reason.GetProperty("count").GetInt32().ShouldBe(120);
        metrics.GetProperty("exclusions").GetArrayLength().ShouldBe(120);

        // Limite de frequência (RN-CRM-03): a segunda campanha logo depois exclui quem acabou de receber.
        var second = Id(await Ok(await w.Admin.PostAsJsonAsync($"{S}/campaigns", new { name = "Lembrete", segmentId = segment, channel = "WhatsApp", message = "Oi {nome}" })));
        var again = await Ok(await w.Admin.PostAsJsonAsync($"{S}/campaigns/{second}/schedule", new { at = (DateTimeOffset?)null }));
        again.GetProperty("sent").GetInt32().ShouldBe(0);
        (await Ok(await w.Admin.GetAsync($"{S}/campaigns/{second}/metrics"))).GetProperty("reasons").EnumerateArray()
            .Single(r => r.GetProperty("reason").GetString()!.StartsWith("Recebeu outra campanha", StringComparison.Ordinal)).GetProperty("count").GetInt32().ShouldBe(380);
        (await w.Admin.PutAsJsonAsync($"{S}/campaigns/{campaign}", new { name = "x", segmentId = segment, channel = "WhatsApp", message = "x" })).StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task CA_CRM_03_pedido_de_200_pago_com_cashback_de_5_credita_10_e_devolucao_total_estorna()
    {
        var w = await WorldAsync();
        await Ok(await w.Admin.PutAsJsonAsync($"{S}/loyalty/program", new { type = "Cashback", active = true, cashbackPercent = 5m, pointsPerReal = 1m, pointValue = 0.05m, expirationDays = 180, minimumRedeem = 5m }));
        var customer = await Customer(w.Admin, "Clara Cashback", "11955556666");
        var item = await Product(w.Admin, "Perfume", 200m);

        await Ok(await w.Admin.PostAsJsonAsync("/api/v1/sales/orders", new { channel = "Pos", serviceType = "Counter", customerId = customer, lines = new[] { new { itemId = item, quantity = 1 } }, place = true })); // não pago: não gera
        var order = await PaidOrder(w.Admin, customer, item, 1);
        await DrainAsync();
        var ledger = await Ok(await w.Admin.GetAsync($"{S}/loyalty/{customer}/ledger"));
        ledger.GetProperty("balance").GetDecimal().ShouldBe(10m);
        ledger.GetProperty("entries").EnumerateArray().Single().GetProperty("kind").GetString().ShouldBe("Earn");
        await DrainAsync(); // evento repetido não credita de novo
        (await Ok(await w.Admin.GetAsync($"{S}/loyalty/{customer}/ledger"))).GetProperty("balance").GetDecimal().ShouldBe(10m);

        await Ok(await w.Admin.PostAsJsonAsync($"/api/v1/sales/orders/{order}/returns", new { reason = "Não gostou", refundMethod = "StoreCredit", lines = new[] { new { orderLineId = (Guid?)null, itemId = item, quantity = 1m, destination = "Restock" } } }));
        await DrainAsync();
        var after = await Ok(await w.Admin.GetAsync($"{S}/loyalty/{customer}/ledger"));
        after.GetProperty("balance").GetDecimal().ShouldBe(0m);
        after.GetProperty("entries").EnumerateArray().Single(e => e.GetProperty("kind").GetString() == "Reverse").GetProperty("amount").GetDecimal().ShouldBe(-10m);

        // Saldo público pelo link e resgate como crédito na loja.
        var second = await PaidOrder(w.Admin, customer, item, 1);
        await DrainAsync();
        var token = (await Ok(await w.Admin.GetAsync($"{S}/loyalty/{customer}/ledger"))).GetProperty("token").GetString();
        (await Ok(await Public(w.Host).GetAsync($"/api/v1/public/crm/loyalty/{token}"))).GetProperty("balance").GetDecimal().ShouldBe(10m);
        await Fails(await w.Admin.PostAsJsonAsync($"{S}/loyalty/{customer}/redeem", new { amount = 2m }), HttpStatusCode.BadRequest, "crm.redeem_too_low");
        (await Ok(await w.Admin.PostAsJsonAsync($"{S}/loyalty/{customer}/redeem", new { amount = 10m }))).GetProperty("balance").GetDecimal().ShouldBe(0m);
        (await Ok(await w.Admin.GetAsync($"/api/v1/sales/customers/{customer}/store-credit"))).GetProperty("balance").GetDecimal().ShouldBe(210m); // 200 da devolução + 10 do resgate
        second.ShouldNotBe(Guid.Empty);
    }

    [Fact]
    public async Task CA_CRM_04_negocio_ganho_com_gerar_os_cria_a_os_com_cliente_e_itens()
    {
        var w = await WorldAsync();
        var customer = await Customer(w.Admin, "Condomínio Jardins", "1133334444");
        var service = await (await w.Admin.PostAsJsonAsync("/api/v1/catalog/items", new { name = "Instalação split 12k", type = "Service", unit = "UN", price = 650m, trackStock = false, channels = new[] { "serviceorders" } })).Content.ReadFromJsonAsync<Guid>();
        var pipeline = (await Ok(await w.Admin.GetAsync($"{S}/pipelines"))).EnumerateArray().Single();
        pipeline.GetProperty("stages").GetArrayLength().ShouldBe(4);

        var deal = await Ok(await w.Admin.PostAsJsonAsync($"{S}/deals", new { title = "3 splits no salão de festas", customerId = customer, items = new[] { new { itemId = service, quantity = 3m } } }));
        deal.GetProperty("value").GetDecimal().ShouldBe(1950m); // preço do catálogo × quantidade
        deal.GetProperty("stageName").GetString().ShouldBe("Novo contato");
        var moved = await Ok(await w.Admin.PatchAsJsonAsync($"{S}/deals/{Id(deal)}/stage", new { stageId = pipeline.GetProperty("stages")[2].GetProperty("id").GetGuid() }));
        moved.GetProperty("stageName").GetString().ShouldBe("Proposta enviada");

        var won = await Ok(await w.Admin.PostAsJsonAsync($"{S}/deals/{Id(deal)}/win", new { action = "ServiceOrder" }));
        won.GetProperty("status").GetString().ShouldBe("Won");
        won.GetProperty("generatedType").GetString().ShouldBe("ServiceOrder");
        var os = await Ok(await w.Admin.GetAsync($"/api/v1/service-orders/{won.GetProperty("generatedId").GetGuid()}"));
        os.GetProperty("customerId").GetGuid().ShouldBe(customer);
        var item = os.GetProperty("items").EnumerateArray().Single();
        item.GetProperty("itemId").GetGuid().ShouldBe(service);
        item.GetProperty("quantity").GetDecimal().ShouldBe(3m);
        await Fails(await w.Admin.PostAsJsonAsync($"{S}/deals/{Id(deal)}/lose", new { reason = "x" }), HttpStatusCode.Conflict, "crm.deal_closed");

        // Orçamento a partir de outro negócio; perda exige motivo.
        var quoteDeal = await Ok(await w.Admin.PostAsJsonAsync($"{S}/deals", new { title = "Manutenção anual", customerId = customer, items = new[] { new { itemId = service, quantity = 1m } } }));
        var quoted = await Ok(await w.Admin.PostAsJsonAsync($"{S}/deals/{Id(quoteDeal)}/win", new { action = "Quote" }));
        quoted.GetProperty("generatedType").GetString().ShouldBe("Quote");
        var lost = await Ok(await w.Admin.PostAsJsonAsync($"{S}/deals", new { title = "Sem cliente", customerName = "Avulso" }));
        await Fails(await w.Admin.PostAsJsonAsync($"{S}/deals/{Id(lost)}/win", new { action = "ServiceOrder" }), HttpStatusCode.BadRequest, "crm.customer_required");
        await Fails(await w.Admin.PostAsJsonAsync($"{S}/deals/{Id(lost)}/lose", new { reason = "" }), HttpStatusCode.BadRequest, "crm.loss_reason");
        (await Ok(await w.Admin.PostAsJsonAsync($"{S}/deals/{Id(lost)}/lose", new { reason = "Preço" }))).GetProperty("lostReason").GetString().ShouldBe("Preço");
    }

    [Fact]
    public async Task F11_BE_02_e_08_lead_publico_com_anti_spam_convertido_em_cliente_e_negocio()
    {
        var w = await WorldAsync();
        var pub = Public(w.Host);
        await Fails(await pub.PostAsJsonAsync("/api/v1/public/crm/leads", new { name = "Robô", phone = "11911110000", website = "http://spam.test" }), HttpStatusCode.BadRequest, "crm.invalid_lead");
        for (var i = 0; i < 3; i++)
        {
            (await pub.PostAsJsonAsync("/api/v1/public/crm/leads", new { name = "Marta Solar", phone = "(11) 98888-1212", message = $"Quero orçamento de energia solar {i}", utmSource = "instagram", utmCampaign = "verao" })).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        await Fails(await pub.PostAsJsonAsync("/api/v1/public/crm/leads", new { name = "Marta Solar", phone = "11988881212" }), HttpStatusCode.BadRequest, "crm.too_many_leads");

        var leads = await Ok(await w.Admin.GetAsync($"{S}/leads?status=New"));
        leads.GetArrayLength().ShouldBe(3);
        var lead = leads[0];
        lead.GetProperty("utmSource").GetString().ShouldBe("instagram");
        var converted = await Ok(await w.Admin.PostAsJsonAsync($"{S}/leads/{Id(lead)}/convert", new { createDeal = true, dealTitle = "Usina 5 kWp", value = 25000m }));
        converted.GetProperty("status").GetString().ShouldBe("Converted");
        var deal = await Ok(await w.Admin.GetAsync($"{S}/deals/{converted.GetProperty("dealId").GetGuid()}"));
        deal.GetProperty("customerId").GetGuid().ShouldBe(converted.GetProperty("customerId").GetGuid());
        deal.GetProperty("value").GetDecimal().ShouldBe(25000m);
        deal.GetProperty("source").GetString().ShouldBe("site");
        await Fails(await w.Admin.PostAsync($"{S}/leads/{Id(lead)}/discard", null), HttpStatusCode.Conflict, "crm.lead_closed");
        (await Ok(await w.Admin.PostAsync($"{S}/leads/{Id(leads[1])}/discard", null))).GetProperty("status").GetString().ShouldBe("Discarded");
    }

    [Fact]
    public async Task F11_BE_03_hoje_mostra_tarefas_vencidas_aniversariantes_e_retorno_sugerido_e_a_ficha_360()
    {
        var w = await WorldAsync();
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-3));
        var customer = await (await w.Admin.PostAsJsonAsync("/api/v1/customers", new { type = "Individual", name = "Bia Aniversariante", phone = "11977770000", birthDate = new DateOnly(1990, today.Month, today.Day) })).Content.ReadFromJsonAsync<Guid>();
        var brow = await Product(w.Admin, "Design de sobrancelha", 60m);
        await Ok(await w.Admin.PutAsJsonAsync($"{S}/settings", new { marketingIntervalDays = 3, quietStartHour = 0, quietEndHour = 0, surveyEnabled = false, surveyDelayHours = 0, surveyCooldownDays = 30, attributionDays = 7,
            returnRules = new[] { new { itemId = brow, itemName = "Design de sobrancelha", days = 3 } } }));
        await PaidOrder(w.Admin, customer, brow, 1);
        var overdue = await Ok(await w.Admin.PostAsJsonAsync($"{S}/activities", new { type = "Call", title = "Ligar para confirmar retorno", customerId = customer, dueAt = DateTimeOffset.UtcNow.AddHours(-2) }));
        overdue.GetProperty("overdue").GetBoolean().ShouldBeTrue();
        await Ok(await w.Admin.PostAsJsonAsync($"{S}/activities", new { type = "Task", title = "Tarefa da semana que vem", dueAt = DateTimeOffset.UtcNow.AddDays(7) }));

        var dashboard = await Ok(await w.Admin.GetAsync($"{S}/today"));
        dashboard.GetProperty("tasks").EnumerateArray().Single().GetProperty("title").GetString().ShouldBe("Ligar para confirmar retorno");
        var birthday = dashboard.GetProperty("birthdays").EnumerateArray().Single();
        birthday.GetProperty("today").GetBoolean().ShouldBeTrue();
        var suggested = dashboard.GetProperty("returns").EnumerateArray().Single();
        suggested.GetProperty("itemName").GetString().ShouldBe("Design de sobrancelha");
        suggested.GetProperty("dueDate").GetString().ShouldBe(today.AddDays(3).ToString("yyyy-MM-dd"));

        await Ok(await w.Admin.PostAsJsonAsync($"{S}/activities/{Id(overdue)}/complete", new { outcome = "Agendou para sexta" }));
        await Ok(await w.Admin.PostAsJsonAsync($"{S}/activities", new { type = "Note", title = "Prefere atendimento à tarde", customerId = customer }));
        var view = await Ok(await w.Admin.GetAsync($"{S}/customers/{customer}"));
        view.GetProperty("indicators").GetProperty("orders").GetInt32().ShouldBe(1);
        view.GetProperty("indicators").GetProperty("class").GetString().ShouldBe("New");
        var kinds = view.GetProperty("timeline").EnumerateArray().Select(t => t.GetProperty("kind").GetString()).ToList();
        kinds.ShouldContain("Purchase");
        kinds.Count(k => k == "Activity").ShouldBe(2);
        view.GetProperty("openActivities").GetArrayLength().ShouldBe(0);
        (await Ok(await w.Admin.PostAsync($"{S}/metrics/refresh", null))).GetInt32().ShouldBe(1);
    }

    [Fact]
    public async Task F11_BE_07_nps_automatico_depois_do_pedido_concluido_com_painel()
    {
        var w = await WorldAsync();
        var item = await Product(w.Admin, "Combo", 40m);
        var happy = await Customer(w.Admin, "Rui Promotor", "11944440001");
        var sad = await Customer(w.Admin, "Lia Detratora", "11944440002");
        await PaidOrder(w.Admin, happy, item, 1, complete: true);
        await PaidOrder(w.Admin, sad, item, 1, complete: true);
        await PaidOrder(w.Admin, sad, item, 1, complete: true); // segundo pedido no intervalo mínimo: sem nova pesquisa
        await DrainAsync();
        (await Ok(await w.Admin.PostAsync($"{S}/surveys/dispatch", null))).GetInt32().ShouldBe(2);

        var tokens = new List<string>();
        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantContextSetter>().SetTenant(w.Tenant);
            var db = scope.ServiceProvider.GetRequiredService<Mawi.Modules.Crm.Infrastructure.CrmDbContext>();
            tokens.AddRange(await db.Surveys.OrderBy(s => s.CustomerName).Select(s => s.Token).ToListAsync());
        }

        tokens.Count.ShouldBe(2);
        var pub = Public(w.Host);
        (await Ok(await pub.GetAsync($"/api/v1/public/crm/surveys/{tokens[0]}"))).GetProperty("firstName").GetString().ShouldBe("Lia");
        await Fails(await pub.PostAsJsonAsync($"/api/v1/public/crm/surveys/{tokens[0]}", new { score = 11 }), HttpStatusCode.BadRequest, "crm.invalid_survey");
        (await pub.PostAsJsonAsync($"/api/v1/public/crm/surveys/{tokens[0]}", new { score = 4, comment = "Demorou" })).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await pub.PostAsJsonAsync($"/api/v1/public/crm/surveys/{tokens[1]}", new { score = 10 })).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await Fails(await pub.PostAsJsonAsync($"/api/v1/public/crm/surveys/{tokens[1]}", new { score = 0 }), HttpStatusCode.Conflict, "crm.survey_answered");

        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-3));
        var nps = await Ok(await w.Admin.GetAsync($"{S}/nps?from={today.AddDays(-1):yyyy-MM-dd}&to={today.AddDays(1):yyyy-MM-dd}"));
        nps.GetProperty("responses").GetInt32().ShouldBe(2);
        nps.GetProperty("promoters").GetInt32().ShouldBe(1);
        nps.GetProperty("detractors").GetInt32().ShouldBe(1);
        nps.GetProperty("score").GetInt32().ShouldBe(0);
        nps.GetProperty("items").EnumerateArray().Single(i => i.GetProperty("category").GetString() == "Detractor").GetProperty("comment").GetString().ShouldBe("Demorou");
    }

    [Fact]
    public async Task F11_BE_06_cartao_de_selos_e_programa_de_pontos()
    {
        var w = await WorldAsync();
        var cut = await Product(w.Admin, "Corte masculino", 50m);
        var gel = await Product(w.Admin, "Gel fixador", 30m);
        var card = Id(await Ok(await w.Admin.PostAsJsonAsync($"{S}/stamp-cards", new { name = "Cartão fidelidade", itemIds = new[] { cut }, required = 3, reward = "1 corte grátis" })));
        await Ok(await w.Admin.PutAsJsonAsync($"{S}/loyalty/program", new { type = "Points", active = true, cashbackPercent = 0m, pointsPerReal = 2m, pointValue = 0.05m, expirationDays = 0, minimumRedeem = 100m, excludedItemIds = new[] { gel } }));
        var customer = await Customer(w.Admin, "Leo Selo", "11933330000");
        await PaidOrder(w.Admin, customer, cut, 2);
        await PaidOrder(w.Admin, customer, gel, 1); // gel excluído dos pontos e não conta selo
        await PaidOrder(w.Admin, customer, cut, 1);
        await DrainAsync();

        var ledger = await Ok(await w.Admin.GetAsync($"{S}/loyalty/{customer}/ledger"));
        ledger.GetProperty("balance").GetDecimal().ShouldBe(300m); // R$ 150 em cortes × 2 pontos
        ledger.GetProperty("moneyValue").GetDecimal().ShouldBe(15m);
        var stamps = ledger.GetProperty("stamps").EnumerateArray().Single();
        stamps.GetProperty("rewardsAvailable").GetInt32().ShouldBe(1);
        stamps.GetProperty("stamps").GetInt32().ShouldBe(0);
        var used = await Ok(await w.Admin.PostAsJsonAsync($"{S}/stamp-cards/{card}/redeem", new { customerId = customer }));
        used.GetProperty("stamps").GetArrayLength().ShouldBe(0);
        await Fails(await w.Admin.PostAsJsonAsync($"{S}/stamp-cards/{card}/redeem", new { customerId = customer }), HttpStatusCode.BadRequest, "crm.no_reward");
    }

    [Fact]
    public async Task Empresa_sem_configuracao_de_crm_envia_a_primeira_campanha_sem_erro()
    {
        // Regressão: o envio lê as configurações mais de uma vez antes de salvar; sem configuração gravada,
        // a padrão era criada duas vezes e o banco recusava (chave única por empresa).
        var c = fixture.Factory.ClientFor(Guid.CreateVersion7(), "*");
        var customer = (await Ok(await c.PostAsJsonAsync("/api/v1/customers", new { type = "Individual", name = "Primeira Campanha", phone = "11977001100" }))).GetGuid();
        await Ok(await c.PostAsJsonAsync($"/api/v1/customers/{customer}/consents", new { purpose = "marketing_whatsapp", granted = true, channel = "balcao", text = "Aceito ofertas." }));
        var segment = Id(await Ok(await c.PostAsJsonAsync($"{S}/segments", new { name = "Todos", filter = new { } })));
        var campaign = Id(await Ok(await c.PostAsJsonAsync($"{S}/campaigns", new { name = "Primeira", segmentId = segment, channel = "WhatsApp", message = "Oi {nome}" })));
        await Ok(await c.PostAsJsonAsync($"{S}/campaigns/{campaign}/schedule", new { at = (DateTimeOffset?)null }));
        (await Ok(await c.GetAsync($"{S}/settings"))).GetProperty("marketingIntervalDays").GetInt32().ShouldBeGreaterThan(0);

        // A lista mostra a campanha mais nova primeiro.
        await Ok(await c.PostAsJsonAsync($"{S}/campaigns", new { name = "Segunda", segmentId = segment, channel = "WhatsApp", message = "Oi {nome}" }));
        (await Ok(await c.GetAsync($"{S}/campaigns"))).EnumerateArray().Select(x => x.GetProperty("name").GetString()).ShouldBe(["Segunda", "Primeira"]);
    }
}
