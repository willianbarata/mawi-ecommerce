using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Orbe.Api.IntegrationTests.Infrastructure;
using Orbe.Infrastructure.Jobs;
using Orbe.Infrastructure.Outbox;
using Orbe.Modules.Fiscal.Domain;
using Orbe.Modules.Fiscal.Infrastructure;
using Orbe.Modules.Sales.Infrastructure;
using Shouldly;
using Xunit;

namespace Orbe.Api.IntegrationTests.Modules;

/// <summary>Regras puras do fiscal (motor de tributos, chave de acesso, prazos) — tabela de casos (F6-QA-01).</summary>
public sealed class FiscalDomainTests
{
    private static readonly Guid Tenant = Guid.CreateVersion7();

    private static List<TaxRule> Presets() => TaxEngine.SimplesPresets().Select(p => TaxRule.Create(Tenant, p, preset: true).Value).ToList();

    [Theory]
    [InlineData("SaleInState", "21069090", "SimplesNacional", 100, "5102", "102", 0, 0.90, 0.10)]
    [InlineData("SaleOutOfState", "21069090", "SimplesNacional", 100, "6102", "102", 0, 0.90, 0.10)]
    [InlineData("SaleInState", "61091000", "LucroPresumido", 200, "5102", "00", 36.00, 1.80, 0.20)]
    [InlineData("Service", "", "SimplesNacional", 150, "5933", "", 0, 1.35, 0.15)]
    public void F6_QA_01_calculo_de_tributos_por_regime_e_operacao(string operation, string ncm, string regime, decimal value, string cfop, string taxCode, decimal icms, decimal cbs, decimal ibs)
    {
        var rule = TaxEngine.Pick(Presets(), Enum.Parse<TaxOperation>(operation), ncm, Enum.Parse<TaxRegime>(regime), new DateOnly(2026, 11, 28)).ShouldNotBeNull();
        var taxed = TaxEngine.Apply(rule, value);
        taxed.Cfop.ShouldBe(cfop);
        taxed.TaxCode.ShouldBe(taxCode);
        taxed.Icms.ShouldBe(icms);
        taxed.Cbs.ShouldBe(cbs);
        taxed.Ibs.ShouldBe(ibs);
    }

    [Fact]
    public void F6_BE_03_regra_por_ncm_e_vigencia_vence_a_generica()
    {
        var rules = Presets();
        rules.Add(TaxRule.Create(Tenant, new TaxRuleData("Bebidas frias 2027", TaxOperation.SaleInState, "2202", TaxRegime.SimplesNacional, new DateOnly(2027, 1, 1), null, "5405", "500", "49", new TaxRates(0, 0, 0, 0, 8.8m, 0.1m, 2m))).Value);

        TaxEngine.Pick(rules, TaxOperation.SaleInState, "22021000", TaxRegime.SimplesNacional, new DateOnly(2026, 12, 31))!.Cfop.ShouldBe("5102");
        var future = TaxEngine.Pick(rules, TaxOperation.SaleInState, "22021000", TaxRegime.SimplesNacional, new DateOnly(2027, 1, 2))!;
        future.Cfop.ShouldBe("5405");
        TaxEngine.Apply(future, 10m).Is.ShouldBe(0.20m); // Imposto Seletivo da reforma
        TaxRule.Create(Tenant, new TaxRuleData("CFOP errado", TaxOperation.SaleInState, null, null, new DateOnly(2026, 1, 1), null, "6102", "102", "49", new TaxRates(0, 0, 0, 0, 0, 0, 0))).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void Chave_de_acesso_tem_44_digitos_e_digito_verificador_modulo_11()
    {
        var key = AccessKeys.Build(35, new DateTimeOffset(2026, 11, 28, 12, 0, 0, TimeSpan.Zero), "45.723.174/0001-10", FiscalDocumentType.Nfce, 1, 123, false, 12345678);
        key.Length.ShouldBe(44);
        key[..2].ShouldBe("35");
        key.Substring(20, 2).ShouldBe("65");
        AccessKeys.IsValid(key).ShouldBeTrue();
        AccessKeys.IsValid(key[..43] + ((key[43] - '0' + 1) % 10)).ShouldBeFalse();
    }

    [Fact]
    public void CA_FIS_02_cancelamento_fora_do_prazo_orienta_nota_de_devolucao()
    {
        var issued = new DateTimeOffset(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);
        var nfce = FiscalDocument.Create(Tenant, FiscalDocumentType.Nfce, FiscalEnvironment.Homologation, null, null, 1, 1, 1, new FiscalRecipient(null, null, null), [], 0, 0, issued);
        nfce.Authorize("135", "<xml/>", issued).IsSuccess.ShouldBeTrue();
        nfce.CanCancel(issued.AddMinutes(29)).IsSuccess.ShouldBeTrue();
        var late = nfce.CanCancel(issued.AddMinutes(31));
        late.Error.Code.ShouldBe("fiscal.cancel_window_expired");
        late.Error.Message.ShouldContain("devolução");

        var nfe = FiscalDocument.Create(Tenant, FiscalDocumentType.Nfe, FiscalEnvironment.Homologation, null, null, 1, 1, 1, new FiscalRecipient("A", "11144477735", null), [], 0, 0, issued);
        nfe.Authorize("135", "<xml/>", issued);
        nfe.CanCancel(issued.AddHours(23)).IsSuccess.ShouldBeTrue();
        nfe.CanCancel(issued.AddHours(25)).Error.Message.ShouldContain("NF-e de devolução");
        nfe.CanCorrect("Corrigir o endereço de entrega do destinatário", issued.AddDays(31)).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void RN_FIS_07_producao_exige_checklist_e_provedor_real()
    {
        var config = FiscalConfig.CreateDefault(Tenant, Guid.Empty);
        var now = new DateTimeOffset(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);
        config.SwitchEnvironment(FiscalEnvironment.Production, true, false, now).Error.Code.ShouldBe("fiscal.checklist_incomplete");
        config.Update(TaxRegime.SimplesNacional, "SP", "110042490114", null, null, now.AddDays(200), "CN=Teste", "1", "TOKEN-TESTE-1234", null, false, [], []).IsSuccess.ShouldBeTrue();
        config.SwitchEnvironment(FiscalEnvironment.Production, false, true, now).Error.Code.ShouldBe("fiscal.production_unavailable");
        config.Environment.ShouldBe(FiscalEnvironment.Homologation);
        config.CscTokenLast4.ShouldBe("1234");
    }
}

[Collection(ApiCollection.Name)]
public sealed class FiscalEndpointTests(ApiFixture fixture)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static async Task<JsonElement> Ok(HttpResponseMessage r)
    {
        var body = await r.Content.ReadAsStringAsync();
        r.IsSuccessStatusCode.ShouldBeTrue(body);
        return string.IsNullOrEmpty(body) ? default : JsonSerializer.Deserialize<JsonElement>(body, Json);
    }

    private async Task DeliverAsync()
    {
        var scopes = fixture.Factory.Services.GetRequiredService<IServiceScopeFactory>();
        // O outbox é compartilhado por todos os testes: processa até esvaziar (vendas → fiscal → fiscal).
        for (var i = 0; i < 40; i++)
        {
            var sales = await OutboxProcessor<SalesDbContext>.ProcessBatchAsync(scopes, NullLogger.Instance, CancellationToken.None);
            var fiscal = await OutboxProcessor<FiscalDbContext>.ProcessBatchAsync(scopes, NullLogger.Instance, CancellationToken.None);
            if (sales == 0 && fiscal == 0)
            {
                break;
            }
        }
    }

    private sealed record World(HttpClient Admin, Guid Pizza, Guid Service);

    private async Task<World> WorldAsync(bool presets = true)
    {
        var admin = fixture.Factory.ClientFor(Guid.CreateVersion7(), "*");
        if (presets)
        {
            await Ok(await admin.PostAsync("/api/v1/fiscal/rules/presets", null));
        }

        var fiscal = new { ncm = "19059090", cest = (string?)null, cfop = "5102", origin = 0, taxCode = "102", serviceCode = (string?)null, cbsIbsClass = (string?)null };
        var pizza = await (await admin.PostAsJsonAsync("/api/v1/catalog/items", new { type = "Product", name = "Pizza Fiscal", price = 50m, unit = "UN", trackStock = false, fiscal })).Content.ReadFromJsonAsync<Guid>();
        var service = await (await admin.PostAsJsonAsync("/api/v1/catalog/items", new { type = "Service", name = "Instalação", price = 80m, unit = "UN", trackStock = false })).Content.ReadFromJsonAsync<Guid>();
        return new World(admin, pizza, service);
    }

    private static async Task<Guid> PaidOrderAsync(HttpClient admin, string channel, params (Guid Item, decimal Qty)[] lines)
    {
        var order = await Ok(await admin.PostAsJsonAsync("/api/v1/sales/orders", new { channel, serviceType = "Counter", customerName = "Consumidor", lines = lines.Select(l => new { itemId = l.Item, quantity = l.Qty }).ToArray(), place = true }));
        var id = order.GetProperty("id").GetGuid();
        await Ok(await admin.PostAsJsonAsync($"/api/v1/sales/orders/{id}/payments", new { method = "Cash", amount = order.GetProperty("total").GetDecimal() }));
        return id;
    }

    [Fact]
    public async Task CA_FIS_01_venda_no_pdv_emite_nfce_automatica_em_homologacao_com_danfe()
    {
        var w = await WorldAsync();
        var config = await Ok(await w.Admin.GetAsync("/api/v1/fiscal/config"));
        config.GetProperty("environment").GetString().ShouldBe("Homologation");
        config.GetProperty("provider").GetString().ShouldBe("simulated");
        config.GetProperty("providerSupportsProduction").GetBoolean().ShouldBeFalse();

        var orderId = await PaidOrderAsync(w.Admin, "Pos", (w.Pizza, 2));
        var started = DateTimeOffset.UtcNow;
        await DeliverAsync();
        (DateTimeOffset.UtcNow - started).ShouldBeLessThan(TimeSpan.FromSeconds(5));

        var docs = await Ok(await w.Admin.GetAsync($"/api/v1/fiscal/orders/{orderId}/documents"));
        var nfce = docs.EnumerateArray().ShouldHaveSingleItem();
        nfce.GetProperty("type").GetString().ShouldBe("Nfce");
        nfce.GetProperty("status").GetString().ShouldBe("Authorized");
        nfce.GetProperty("accessKey").GetString()!.Length.ShouldBe(44);
        nfce.GetProperty("total").GetDecimal().ShouldBe(100m);
        nfce.GetProperty("taxesTotal").GetDecimal().ShouldBe(1.00m); // CBS 0,9% + IBS 0,1%
        var id = nfce.GetProperty("id").GetGuid();

        var xml = await (await w.Admin.GetAsync($"/api/v1/fiscal/documents/{id}/xml")).Content.ReadAsStringAsync();
        xml.ShouldContain("<tpAmb>2</tpAmb>");
        xml.ShouldContain("<mod>65</mod>");
        var danfe = await (await w.Admin.GetAsync($"/api/v1/fiscal/documents/{id}/danfe")).Content.ReadAsStringAsync();
        danfe.ShouldContain("SEM VALOR FISCAL");

        // Evento repetido não duplica a nota (idempotência da emissão automática).
        (await w.Admin.PostAsync($"/api/v1/fiscal/orders/{orderId}/issue", null)).StatusCode.ShouldBe(HttpStatusCode.Conflict);

        // Produção bloqueada: checklist incompleto e provedor simulado.
        (await w.Admin.PostAsJsonAsync("/api/v1/fiscal/config/environment", new { environment = "Production" })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task CA_FIS_01_sefaz_fora_nfce_entra_em_contingencia_e_transmite_depois()
    {
        var w = await WorldAsync();
        var cfg = await Ok(await w.Admin.GetAsync("/api/v1/fiscal/config"));
        object Save(bool outage) => new
        {
            regime = "SimplesNacional", stateCode = "SP", stateRegistration = "110042490114", municipalRegistration = (string?)null, municipalServiceCode = (string?)null,
            certificateExpiresAt = DateTimeOffset.UtcNow.AddDays(20), certificateSubject = "CN=Teste", cscId = "1", cscToken = (string?)null, accountantEmail = "contador@teste.com",
            simulateSefazOutage = outage, series = cfg.GetProperty("series"), autoIssue = cfg.GetProperty("autoIssue"),
        };
        var saved = await Ok(await w.Admin.PutAsJsonAsync("/api/v1/fiscal/config", Save(true)));
        saved.GetProperty("certificateAlert").GetBoolean().ShouldBeTrue(); // F6-BE-10: vence em 20 dias

        var orderId = await PaidOrderAsync(w.Admin, "Pos", (w.Pizza, 1));
        await DeliverAsync();
        var doc = (await Ok(await w.Admin.GetAsync($"/api/v1/fiscal/orders/{orderId}/documents"))).EnumerateArray().Single();
        doc.GetProperty("status").GetString().ShouldBe("Contingency");
        doc.GetProperty("contingency").GetBoolean().ShouldBeTrue();
        var danfe = await (await w.Admin.GetAsync($"/api/v1/fiscal/documents/{doc.GetProperty("id").GetGuid()}/danfe")).Content.ReadAsStringAsync();
        danfe.ShouldContain("CONTINGÊNCIA");

        cfg = await Ok(await w.Admin.GetAsync("/api/v1/fiscal/config")); // séries já avançaram
        await Ok(await w.Admin.PutAsJsonAsync("/api/v1/fiscal/config", Save(false)));
        (await Ok(await w.Admin.PostAsync("/api/v1/fiscal/documents/transmit-contingency", null))).GetInt32().ShouldBe(1);
        var after = (await Ok(await w.Admin.GetAsync($"/api/v1/fiscal/orders/{orderId}/documents"))).EnumerateArray().Single();
        after.GetProperty("status").GetString().ShouldBe("Authorized");

        // Alerta do certificado vai por e-mail ao contador.
        (await Ok(await w.Admin.PostAsync("/api/v1/fiscal/config/certificate-check", null))).GetInt32().ShouldBeLessThanOrEqualTo(20);
        (await w.Admin.GetStringAsync("/api/v1/notifications/messages")).ShouldContain("Certificado digital vencendo");
    }

    [Fact]
    public async Task F6_BE_08_fechamento_do_mes_anterior_vai_ao_contador_uma_vez_pela_rotina()
    {
        var w = await WorldAsync();
        var cfg = await Ok(await w.Admin.GetAsync("/api/v1/fiscal/config"));
        await Ok(await w.Admin.PutAsJsonAsync("/api/v1/fiscal/config", new
        {
            regime = "SimplesNacional", stateCode = "SP", stateRegistration = "110042490114", municipalRegistration = (string?)null, municipalServiceCode = (string?)null,
            certificateExpiresAt = DateTimeOffset.UtcNow.AddDays(200), certificateSubject = "CN=Teste", cscId = "1", cscToken = (string?)null, accountantEmail = "contador@teste.com",
            simulateSefazOutage = false, series = cfg.GetProperty("series"), autoIssue = cfg.GetProperty("autoIssue"),
        }));

        var tenant = Guid.Parse(JsonDocumentTenant(w.Admin));
        var runner = new TenantRoutinesBackgroundService(fixture.Factory.Services.GetRequiredService<IServiceScopeFactory>(), NullLogger<TenantRoutinesBackgroundService>.Instance);
        await runner.RunForTenantsAsync([tenant], CancellationToken.None, force: true);
        await runner.RunForTenantsAsync([tenant], CancellationToken.None, force: true); // o mês já enviado não repete

        var local = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo"));
        var month = new DateTime(local.Year, local.Month, 1).AddMonths(-1).ToString("yyyy-MM");
        var messages = await w.Admin.GetStringAsync("/api/v1/notifications/messages");
        System.Text.RegularExpressions.Regex.Matches(messages, $"Fechamento fiscal {month}").Count.ShouldBe(1);
        messages.ShouldNotContain("Certificado digital vencendo"); // certificado longe de vencer
    }

    [Fact]
    public async Task F6_BE_06_rejeicao_traduzida_com_acao_e_reenvio_depois_de_corrigir_o_ncm()
    {
        var w = await WorldAsync();
        var bad = await (await w.Admin.PostAsJsonAsync("/api/v1/catalog/items", new { type = "Product", name = "Refrigerante sem NCM", price = 8m, unit = "UN", trackStock = false })).Content.ReadFromJsonAsync<Guid>();
        var orderId = await PaidOrderAsync(w.Admin, "Phone", (bad, 1));

        var issued = await Ok(await w.Admin.PostAsJsonAsync($"/api/v1/fiscal/orders/{orderId}/issue", new { type = "Nfce" }));
        issued[0].GetProperty("status").GetString().ShouldBe("Processing"); // RN-FIS-01: não espera a SEFAZ
        await DeliverAsync();
        var doc = await Ok(await w.Admin.GetAsync($"/api/v1/fiscal/documents/{issued[0].GetProperty("id").GetGuid()}"));
        doc.GetProperty("status").GetString().ShouldBe("Rejected");
        doc.GetProperty("rejectionCode").GetString().ShouldBe("778");
        doc.GetProperty("rejectionMessage").GetString()!.ShouldContain("Refrigerante sem NCM");
        doc.GetProperty("suggestedAction").GetString()!.ShouldContain("NCM");

        var fiscal = new { ncm = "22021000", cest = (string?)null, cfop = "5102", origin = 0, taxCode = "102", serviceCode = (string?)null, cbsIbsClass = (string?)null };
        await Ok(await w.Admin.PutAsJsonAsync($"/api/v1/catalog/items/{bad}", new { type = "Product", name = "Refrigerante sem NCM", price = 8m, unit = "UN", trackStock = false, fiscal }));
        await Ok(await w.Admin.PostAsJsonAsync($"/api/v1/fiscal/documents/{doc.GetProperty("id").GetGuid()}/retry", new { }));
        await DeliverAsync();
        (await Ok(await w.Admin.GetAsync($"/api/v1/fiscal/documents/{doc.GetProperty("id").GetGuid()}"))).GetProperty("status").GetString().ShouldBe("Authorized");
    }

    [Fact]
    public async Task RN_FIS_03_venda_mista_gera_nfe_de_produtos_e_nfse_de_servicos_com_cancelamento_e_cce()
    {
        var w = await WorldAsync();
        var orderId = await PaidOrderAsync(w.Admin, "ServiceOrder", (w.Pizza, 1), (w.Service, 1));

        (await w.Admin.PostAsJsonAsync($"/api/v1/fiscal/orders/{orderId}/issue", new { type = "Nfe" })).StatusCode.ShouldBe(HttpStatusCode.BadRequest); // NF-e sem CPF/CNPJ
        (await w.Admin.PostAsJsonAsync($"/api/v1/fiscal/orders/{orderId}/issue", new { type = "Nfe", recipientDocument = "111.444.777-36" })).StatusCode.ShouldBe(HttpStatusCode.OK);
        await DeliverAsync();
        var docs = (await Ok(await w.Admin.GetAsync($"/api/v1/fiscal/orders/{orderId}/documents"))).EnumerateArray().ToList();
        docs.Select(d => d.GetProperty("type").GetString()).OrderBy(x => x).ShouldBe(["Nfe", "Nfse"]);
        var nfe = docs.Single(d => d.GetProperty("type").GetString() == "Nfe");
        var nfse = docs.Single(d => d.GetProperty("type").GetString() == "Nfse");
        // CPF com dígito errado → 237 nas duas notas (mesmo destinatário), com a mensagem traduzida.
        nfe.GetProperty("status").GetString().ShouldBe("Rejected");
        nfe.GetProperty("rejectionMessage").GetString()!.ShouldContain("CPF");
        nfse.GetProperty("status").GetString().ShouldBe("Rejected");
        nfse.GetProperty("taxesTotal").GetDecimal().ShouldBe(2.40m); // ISS 2% + CBS 0,9% + IBS 0,1% de R$ 80
        nfse.GetProperty("relatedDocumentId").GetGuid().ShouldBe(nfe.GetProperty("id").GetGuid());

        var nfeId = nfe.GetProperty("id").GetGuid();
        await Ok(await w.Admin.PostAsJsonAsync($"/api/v1/fiscal/documents/{nfeId}/retry", new { recipientDocument = "111.444.777-35" }));
        await Ok(await w.Admin.PostAsJsonAsync($"/api/v1/fiscal/documents/{nfse.GetProperty("id").GetGuid()}/retry", new { recipientDocument = "111.444.777-35" }));
        await DeliverAsync();
        (await Ok(await w.Admin.GetAsync($"/api/v1/fiscal/documents/{nfeId}"))).GetProperty("status").GetString().ShouldBe("Authorized");
        (await Ok(await w.Admin.GetAsync($"/api/v1/fiscal/documents/{nfse.GetProperty("id").GetGuid()}"))).GetProperty("status").GetString().ShouldBe("Authorized");

        // CC-e só em NF-e; texto curto recusado.
        (await w.Admin.PostAsJsonAsync($"/api/v1/fiscal/documents/{nfeId}/correction", new { text = "curto" })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Ok(await w.Admin.PostAsJsonAsync($"/api/v1/fiscal/documents/{nfeId}/correction", new { text = "Complemento do endereço do destinatário: apartamento 82" }))).GetProperty("corrections").GetArrayLength().ShouldBe(1);
        (await w.Admin.PostAsJsonAsync($"/api/v1/fiscal/documents/{nfse.GetProperty("id").GetGuid()}/correction", new { text = "Texto qualquer com mais de quinze letras" })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        // Cancelamento dentro do prazo, com justificativa de 15+ caracteres.
        (await w.Admin.PostAsJsonAsync($"/api/v1/fiscal/documents/{nfeId}/cancel", new { reason = "erro" })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Ok(await w.Admin.PostAsJsonAsync($"/api/v1/fiscal/documents/{nfeId}/cancel", new { reason = "Cliente desistiu da compra antes da entrega" }))).GetProperty("status").GetString().ShouldBe("Canceled");
    }

    [Fact]
    public async Task F6_BE_05_08_inutilizacao_so_de_numeros_livres_e_zip_mensal_com_xmls()
    {
        var w = await WorldAsync();
        await Ok(await w.Admin.GetAsync("/api/v1/fiscal/config")); // emissão automática só depois de configurar o fiscal
        await PaidOrderAsync(w.Admin, "Pos", (w.Pizza, 1));
        await DeliverAsync();

        (await w.Admin.PostAsJsonAsync("/api/v1/fiscal/disablements", new { type = "Nfce", series = 1, fromNumber = 1, toNumber = 3, reason = "Falha no sistema pulou numeração" })).StatusCode.ShouldBe(HttpStatusCode.Conflict);
        await Ok(await w.Admin.PostAsJsonAsync("/api/v1/fiscal/disablements", new { type = "Nfce", series = 1, fromNumber = 50, toNumber = 60, reason = "Falha no sistema pulou numeração" }));
        (await Ok(await w.Admin.GetAsync("/api/v1/fiscal/disablements"))).GetArrayLength().ShouldBe(1);

        var month = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo")).ToString("yyyy-MM");
        var summary = await Ok(await w.Admin.GetAsync($"/api/v1/fiscal/exports/{month}"));
        summary.GetProperty("authorized").GetInt32().ShouldBe(1);
        var zip = await w.Admin.GetByteArrayAsync($"/api/v1/fiscal/exports/{month}/zip");
        using var archive = new ZipArchive(new MemoryStream(zip));
        archive.Entries.Select(e => e.FullName).ShouldContain("resumo.csv");
        archive.Entries.Count(e => e.FullName.EndsWith(".xml", StringComparison.Ordinal)).ShouldBe(1);

        // Contador (somente leitura) vê notas e exportações, mas não emite nem cancela.
        var accountant = fixture.Factory.ClientFor(Guid.Parse(JsonDocumentTenant(w.Admin)), "fiscal.documents.read", "fiscal.exports.read");
        (await accountant.GetAsync($"/api/v1/fiscal/exports/{month}/zip")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await accountant.PostAsJsonAsync("/api/v1/fiscal/disablements", new { type = "Nfce", series = 1, fromNumber = 70, toNumber = 71, reason = "Contador não pode inutilizar" })).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    private static string JsonDocumentTenant(HttpClient client)
    {
        var token = client.DefaultRequestHeaders.Authorization!.Parameter!;
        var payload = token.Split('.')[1];
        payload = payload.PadRight(payload.Length + ((4 - (payload.Length % 4)) % 4), '=').Replace('-', '+').Replace('_', '/');
        var json = JsonDocument.Parse(Convert.FromBase64String(payload));
        return json.RootElement.GetProperty("tenant_id").GetString()!;
    }
}
