using System.Net;
using System.Net.Http.Json;
using Orbe.Api.IntegrationTests.Infrastructure;

namespace Orbe.Api.IntegrationTests.Modules;

[Collection(ApiCollection.Name)]
public sealed class CustomersEndpointTests(ApiFixture fixture)
{
    private const string Url = "/api/v1/customers";

    private sealed record Item(Guid Id, string Name, string? Document, string? Phone, int Assets, string Status);

    private sealed record Paged(List<Item> Items, long TotalCount);

    private sealed record Asset(Guid Id, string AssetType, string Name, Dictionary<string, string> Fields);

    private sealed record Address(Guid Id, string Label, bool IsDefault);

    private sealed record Customer(Guid Id, string Name, string? Document, string? Phone, string? Email, string Status, List<Address> Addresses, List<Asset> Assets, Dictionary<string, bool> ActiveConsents);

    private HttpClient Owner() => fixture.Factory.ClientFor(Guid.CreateVersion7(), "*");

    private static async Task<Guid> Create(HttpClient c, object body)
    {
        var r = await c.PostAsJsonAsync(Url, body);
        r.StatusCode.ShouldBe(HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
        return await r.Content.ReadFromJsonAsync<Guid>();
    }

    private sealed record ImportError(int Line, string Message);

    private sealed record ImportResult(bool DryRun, int Total, int Created, int Skipped, List<ImportError> Errors);

    private static async Task<ImportResult> Import(HttpClient c, string csv, bool dryRun = false, bool allowDuplicates = false)
    {
        var r = await c.PostAsJsonAsync($"{Url}/import", new { csv, dryRun, allowDuplicates });
        r.StatusCode.ShouldBe(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<ImportResult>())!;
    }

    [Fact]
    public async Task F2_FE_11_importacao_com_pre_visualizacao_e_relatorio_por_linha()
    {
        var c = Owner();
        await Create(c, new { type = "Individual", name = "Já Cadastrado", document = "529.982.247-25", phone = "11911112222" });

        const string csv = """
            nome;tipo;documento;celular;email;nascimento;etiquetas;cep;rua;numero;bairro;cidade;uf
            Ana Souza;pf;;11933334444;ana@ex.com;15/03/1990;vip|revenda;01001-000;"Praça da Sé; lado ímpar";1;Sé;São Paulo;SP
            Oficina do Zé Ltda;;11.222.333/0001-81;;contato@ze.com;;;;;;;;
            Repetido;pf;529.982.247-25;;;;;;;;;;
            Mesmo Celular;pf;;11911112222;;;;;;;;;
            ;pf;;;;;;;;;;;
            Data Ruim;pf;;;;31/02/1990;;;;;;;
            """;

        var preview = await Import(c, csv, dryRun: true);
        preview.DryRun.ShouldBeTrue();
        preview.Total.ShouldBe(6);
        preview.Created.ShouldBe(2);
        preview.Skipped.ShouldBe(1);
        preview.Errors.Select(e => e.Line).ShouldBe([4, 5, 6, 7]);
        (await c.GetFromJsonAsync<Paged>($"{Url}?q=Ana"))!.TotalCount.ShouldBe(0); // pré-visualização não grava

        var result = await Import(c, csv);
        result.Created.ShouldBe(2);
        var ana = (await c.GetFromJsonAsync<Paged>($"{Url}?q=Ana Souza"))!.Items.ShouldHaveSingleItem();
        var full = await c.GetFromJsonAsync<Customer>($"{Url}/{ana.Id}");
        full!.Addresses.ShouldHaveSingleItem().IsDefault.ShouldBeTrue();
        var company = (await c.GetFromJsonAsync<Paged>($"{Url}?q=Oficina do Zé"))!.Items.ShouldHaveSingleItem();
        company.Document.ShouldBe("11222333000181");

        // Reimportar: documento e celular já existem.
        var again = await Import(c, csv, dryRun: true);
        again.Created.ShouldBe(0);

        // Confirmando duplicados por celular/e-mail, a linha entra (documento continua bloqueado).
        var allowed = await Import(c, "nome;celular\nMesmo Celular;11911112222\n", allowDuplicates: true);
        allowed.Created.ShouldBe(1);
    }

    [Fact]
    public async Task F2_FE_11_importacao_exige_coluna_nome()
    {
        var r = await Owner().PostAsJsonAsync($"{Url}/import", new { csv = "celular\n11999998888\n" });
        (await r.Content.ReadAsStringAsync()).ShouldContain("customers.import.missing_columns");
    }

    [Fact]
    public async Task RN_CUS_01_cadastro_rapido_e_completo()
    {
        var c = Owner();
        var quick = await Create(c, new { type = "Individual", name = "Cliente Balcão" });
        (await c.GetFromJsonAsync<Customer>($"{Url}/{quick}"))!.Name.ShouldBe("Cliente Balcão");

        var full = await Create(c, new { type = "Individual", name = "Maria Silva", document = "529.982.247-25", phone = "(11) 98765-4321", email = "Maria@Exemplo.com", tags = new[] { "VIP" } });
        var customer = await c.GetFromJsonAsync<Customer>($"{Url}/{full}");
        customer!.Document.ShouldBe("52998224725");
        customer.Phone.ShouldBe("5511987654321");
        customer.Email.ShouldBe("maria@exemplo.com");

        (await c.PostAsJsonAsync(Url, new { type = "Individual", name = "X", document = "123" })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task RN_CUS_02_documento_duplicado_bloqueia_e_celular_duplicado_pede_confirmacao()
    {
        var c = Owner();
        await Create(c, new { type = "Individual", name = "João", document = "52998224725", phone = "11987654321" });

        var dupDoc = await c.PostAsJsonAsync(Url, new { type = "Individual", name = "João 2", document = "529.982.247-25" });
        (await dupDoc.Content.ReadAsStringAsync()).ShouldContain("customers.document_duplicated");

        var dupPhone = await c.PostAsJsonAsync(Url, new { type = "Individual", name = "Esposa do João", phone = "(11) 98765-4321" });
        dupPhone.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await dupPhone.Content.ReadAsStringAsync()).ShouldContain("customers.possible_duplicate");

        await Create(c, new { type = "Individual", name = "Esposa do João", phone = "(11) 98765-4321", allowDuplicate = true });
    }

    [Fact]
    public async Task RN_CUS_03_busca_por_nome_telefone_documento_placa_e_pet()
    {
        var c = Owner();
        var id = await Create(c, new { type = "Individual", name = "José Antônio", document = "52998224725", phone = "11987654321" });
        await c.PostAsJsonAsync($"{Url}/{id}/assets", new { assetType = "vehicle", name = "Gol prata", fields = new Dictionary<string, string> { ["plate"] = "abc-1d23", ["make"] = "VW" } });
        await c.PostAsJsonAsync($"{Url}/{id}/assets", new { assetType = "pet", name = "Thor", fields = new Dictionary<string, string> { ["name"] = "Thor" } });
        await Create(c, new { type = "Individual", name = "Outra Pessoa" });

        async Task<Guid?> Find(string q) => (await c.GetFromJsonAsync<Paged>($"{Url}?q={Uri.EscapeDataString(q)}"))!.Items.SingleOrDefault()?.Id;

        (await Find("jose antonio")).ShouldBe(id);
        (await Find("(11) 98765-4321")).ShouldBe(id);
        (await Find("98765")).ShouldBe(id);
        (await Find("529.982.247-25")).ShouldBe(id);
        (await Find("ABC1D23")).ShouldBe(id);
        (await Find("abc-1d23")).ShouldBe(id);
        (await Find("thor")).ShouldBe(id);
    }

    [Fact]
    public async Task Enderecos_consentimentos_e_ativos()
    {
        var c = Owner();
        var id = await Create(c, new { type = "Individual", name = "Ana" });
        (await c.PostAsJsonAsync($"{Url}/{id}/addresses", new { label = "Casa", isDefault = false, address = new { zipCode = "01001-000", street = "Praça da Sé", number = "100", district = "Sé", city = "São Paulo", state = "SP" } }))
            .StatusCode.ShouldBe(HttpStatusCode.OK);
        (await c.PostAsJsonAsync($"{Url}/{id}/addresses", new { label = "Ruim", isDefault = false, address = new { zipCode = "1", street = "", number = "", district = "", city = "", state = "XX" } }))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        (await c.PostAsJsonAsync($"{Url}/{id}/consents", new { purpose = "marketing_whatsapp", granted = true, channel = "balcão", text = "Aceito ofertas" })).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await c.PostAsJsonAsync($"{Url}/{id}/consents", new { purpose = "spam", granted = true })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        var customer = await c.GetFromJsonAsync<Customer>($"{Url}/{id}");
        customer!.Addresses.Single().IsDefault.ShouldBeTrue();
        customer.ActiveConsents["marketing_whatsapp"].ShouldBeTrue();
        customer.ActiveConsents["marketing_email"].ShouldBeFalse();
    }

    [Fact]
    public async Task Mesclagem_some_da_busca_e_preserva_dados()
    {
        var c = Owner();
        var keep = await Create(c, new { type = "Individual", name = "Carlos Souza", phone = "11911112222" });
        var dup = await Create(c, new { type = "Individual", name = "Carlos S.", email = "carlos@x.com" });
        await c.PostAsJsonAsync($"{Url}/{dup}/assets", new { assetType = "vehicle", name = "Uno", fields = new Dictionary<string, string> { ["plate"] = "XYZ9A88" } });

        (await c.PostAsJsonAsync($"{Url}/merge", new { keepId = keep, removeId = dup })).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var kept = await c.GetFromJsonAsync<Customer>($"{Url}/{keep}");
        kept!.Email.ShouldBe("carlos@x.com");
        kept.Assets.Single().Fields["plate"].ShouldBe("XYZ9A88");
        (await c.GetFromJsonAsync<Paged>($"{Url}?q=carlos"))!.Items.Select(i => i.Id).ShouldBe([keep]);
        (await c.GetFromJsonAsync<Customer>($"{Url}/{dup}"))!.Status.ShouldBe("Merged");
    }

    [Fact]
    public async Task RN_CUS_05_exportacao_e_anonimizacao_do_titular()
    {
        var c = Owner();
        var id = await Create(c, new { type = "Individual", name = "Titular LGPD", document = "52998224725", phone = "11955554444", email = "t@x.com" });

        var export = await c.GetAsync($"{Url}/{id}/export");
        export.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await export.Content.ReadAsStringAsync()).ShouldContain("52998224725");

        (await c.PostAsync($"{Url}/{id}/anonymize", null)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var anonymized = await c.GetFromJsonAsync<Customer>($"{Url}/{id}");
        anonymized!.Document.ShouldBeNull();
        anonymized.Phone.ShouldBeNull();
        anonymized.Status.ShouldBe("Anonymized");
        (await c.GetFromJsonAsync<Paged>($"{Url}?q=titular"))!.TotalCount.ShouldBe(0);

        // Só quem tem a permissão de privacidade pode anonimizar.
        var attendant = fixture.Factory.ClientFor(Guid.CreateVersion7(), "customers.customers.read", "customers.customers.write");
        (await attendant.PostAsync($"{Url}/{Guid.CreateVersion7()}/anonymize", null)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }
}
