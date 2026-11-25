using System.Net;
using System.Net.Http.Json;
using Orbe.Api.IntegrationTests.Infrastructure;

namespace Orbe.Api.IntegrationTests.Modules;

[Collection(ApiCollection.Name)]
public sealed class OrganizationEndpointTests(ApiFixture fixture)
{
    private sealed record Settings(string PrimaryColor, string SecondaryColor, string FontFamily, int Radius, Dictionary<string, string> Terminology);

    private sealed record Establishment(Guid Id, string Name, string? Document, bool IsHeadquarters, bool IsActive, bool IsPaused, bool IsOpenNow, List<OpeningRange> OpeningHours);

    private sealed record OpeningRange(int Day, string Open, string Close);

    private sealed record CustomField(Guid Id, string Target, string Key, string Label, string Type, List<string> Options, bool IsActive);

    private sealed record AssetType(Guid Id, string Code, string Name);

    private HttpClient Owner() => fixture.Factory.ClientFor(Guid.CreateVersion7(), "*");

    [Fact]
    public async Task Aparencia_e_terminologia_do_tenant()
    {
        var client = Owner();
        var defaults = await client.GetFromJsonAsync<Settings>("/api/v1/org/settings");
        defaults!.FontFamily.ShouldBe("Inter");

        var updated = await client.PutAsJsonAsync("/api/v1/org/settings", new
        {
            primaryColor = "#D32F2F",
            secondaryColor = "#00897B",
            fontFamily = "Poppins",
            radius = 16,
            terminology = new Dictionary<string, string> { ["customer"] = "Tutor", ["asset"] = "Pet" },
        });
        updated.StatusCode.ShouldBe(HttpStatusCode.OK);
        var settings = await client.GetFromJsonAsync<Settings>("/api/v1/org/settings");
        settings!.PrimaryColor.ShouldBe("#d32f2f");
        settings.Terminology["customer"].ShouldBe("Tutor");

        (await client.PutAsJsonAsync("/api/v1/org/settings", new { primaryColor = "vermelho", secondaryColor = "#000000", fontFamily = "Inter", radius = 8 }))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await client.PutAsJsonAsync("/api/v1/org/settings", new { primaryColor = "#000000", secondaryColor = "#000000", fontFamily = "Inter", radius = 8, terminology = new { inexistente = "x" } }))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Unidades_com_cnpj_endereco_horarios_e_pausa()
    {
        var client = Owner();
        var list = await client.GetFromJsonAsync<List<Establishment>>("/api/v1/org/establishments");
        list!.Single().IsHeadquarters.ShouldBeTrue();

        var created = await client.PostAsJsonAsync("/api/v1/org/establishments", new
        {
            name = "Filial Centro",
            document = "11.222.333/0001-81",
            taxRegime = "SimplesNacional",
            address = new { zipCode = "01001-000", street = "Praça da Sé", number = "100", district = "Sé", city = "São Paulo", state = "SP" },
            phone = "(11) 98765-4321",
        });
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        var id = await created.Content.ReadFromJsonAsync<Guid>();

        // Aberto 24h todos os dias → aberto agora; pausado → fechado.
        var allDay = Enumerable.Range(0, 7).Select(d => new { day = d, open = "00:00", close = "23:59" }).ToArray();
        (await client.PutAsJsonAsync($"/api/v1/org/establishments/{id}/hours", new { hours = allDay })).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await client.GetFromJsonAsync<List<Establishment>>("/api/v1/org/establishments"))!.Single(e => e.Id == id).IsOpenNow.ShouldBeTrue();

        (await client.PostAsync($"/api/v1/org/establishments/{id}/pause", null)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var paused = (await client.GetFromJsonAsync<List<Establishment>>("/api/v1/org/establishments"))!.Single(e => e.Id == id);
        paused.IsPaused.ShouldBeTrue();
        paused.IsOpenNow.ShouldBeFalse();
        paused.Document.ShouldBe("11222333000181");

        (await client.PostAsJsonAsync("/api/v1/org/establishments", new { name = "Ruim", document = "123" })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task RN_ORG_01_nao_desativa_a_ultima_unidade_ativa()
    {
        var client = Owner();
        var hq = (await client.GetFromJsonAsync<List<Establishment>>("/api/v1/org/establishments"))!.Single();
        var response = await client.PostAsync($"/api/v1/org/establishments/{hq.Id}/deactivate", null);
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await response.Content.ReadAsStringAsync()).ShouldContain("org.establishment.last_active");
    }

    [Fact]
    public async Task Campos_personalizados_com_chave_unica_e_desativacao()
    {
        var client = Owner();
        var body = new { target = "customer", key = "grau_od", label = "Grau OD", type = "Number", required = false, visibleToPublic = false, order = 1 };
        var created = await client.PostAsJsonAsync("/api/v1/org/custom-fields", body);
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        var id = await created.Content.ReadFromJsonAsync<Guid>();

        (await client.PostAsJsonAsync("/api/v1/org/custom-fields", body)).StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await client.PostAsJsonAsync("/api/v1/org/custom-fields", body with { key = "Inválida" })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await client.PostAsJsonAsync("/api/v1/org/custom-fields", body with { target = "planeta", key = "x_y" })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        (await client.PutAsJsonAsync($"/api/v1/org/custom-fields/{id}", new { target = "customer", key = "grau_od", label = "Grau olho direito", type = "Number", required = true, visibleToPublic = false, order = 1, isActive = false }))
            .StatusCode.ShouldBe(HttpStatusCode.OK);
        var fields = await client.GetFromJsonAsync<List<CustomField>>("/api/v1/org/custom-fields?target=customer");
        var field = fields!.Single();
        field.Label.ShouldBe("Grau olho direito");
        field.IsActive.ShouldBeFalse();
    }

    [Fact]
    public async Task Tipos_de_ativo_por_preset_sao_idempotentes()
    {
        var client = Owner();
        var first = await (await client.PostAsync("/api/v1/org/asset-types/presets/vehicle", null)).Content.ReadFromJsonAsync<Guid>();
        var second = await (await client.PostAsync("/api/v1/org/asset-types/presets/vehicle", null)).Content.ReadFromJsonAsync<Guid>();
        second.ShouldBe(first);
        (await client.GetFromJsonAsync<List<AssetType>>("/api/v1/org/asset-types"))!.Single().Name.ShouldBe("Veículo");
        (await client.PostAsync("/api/v1/org/asset-types/presets/nave", null)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Consulta_de_cnpj_e_cep()
    {
        var client = Owner();
        var company = await client.GetAsync("/api/v1/org/lookup/cnpj/11222333000181");
        company.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await company.Content.ReadAsStringAsync()).ShouldContain("Empresa Exemplo LTDA");

        (await client.GetAsync("/api/v1/org/lookup/cnpj/123")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await client.GetAsync("/api/v1/org/lookup/cep/01001000")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await client.GetAsync("/api/v1/org/lookup/cep/99999999")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Cadastro_publico_inicializa_organizacao_pelo_evento()
    {
        // Com o Outbox desligado nos testes, a criação sob demanda garante o mesmo resultado.
        var client = Owner();
        var establishments = await client.GetFromJsonAsync<List<Establishment>>("/api/v1/org/establishments");
        establishments!.Count.ShouldBe(1);
        establishments[0].OpeningHours.Count.ShouldBe(6);
    }
}
