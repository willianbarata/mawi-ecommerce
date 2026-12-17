using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Mawi.Api.IntegrationTests.Infrastructure;
using Mawi.Modules.Template.Contracts;

namespace Mawi.Api.IntegrationTests.Modules;

[Collection(ApiCollection.Name)]
public sealed class TemplateItemsEndpointTests(ApiFixture fixture)
{
    private const string Url = "/api/v1/template/items";

    private sealed record ItemDto(Guid Id, string Name, string? Description, decimal Price, string Status);

    private sealed record Paged(List<ItemDto> Items, int Page, int PageSize, long TotalCount);

    private HttpClient Owner(Guid tenant) => fixture.Factory.ClientFor(tenant, "*");

    [Fact]
    public async Task Crud_completo()
    {
        var tenant = Guid.CreateVersion7();
        var client = Owner(tenant);

        var create = await client.PostAsJsonAsync(Url, new { name = "Pizza Calabresa", description = "Grande", price = 49.90m });
        create.StatusCode.ShouldBe(HttpStatusCode.Created);
        var id = await create.Content.ReadFromJsonAsync<Guid>();
        create.Headers.Location!.ToString().ShouldBe($"{Url}/{id}");

        var item = await client.GetFromJsonAsync<ItemDto>($"{Url}/{id}");
        item!.Name.ShouldBe("Pizza Calabresa");
        item.Price.ShouldBe(49.90m);

        (await client.PutAsJsonAsync($"{Url}/{id}", new { name = "Pizza Calabresa G", price = 52m })).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var list = await client.GetFromJsonAsync<Paged>($"{Url}?q=calab");
        list!.TotalCount.ShouldBe(1);
        list.Items[0].Name.ShouldBe("Pizza Calabresa G");

        (await client.DeleteAsync($"{Url}/{id}")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await client.GetAsync($"{Url}/{id}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Validacao_retorna_problem_details_com_erros_por_campo()
    {
        var response = await Owner(Guid.CreateVersion7()).PostAsJsonAsync(Url, new { name = "", price = -1m });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        json.RootElement.GetProperty("code").GetString().ShouldBe("validation.failed");
        var errors = json.RootElement.GetProperty("errors");
        errors.GetProperty("name")[0].GetString().ShouldBe("Informe o nome.");
        errors.GetProperty("price")[0].GetString().ShouldBe("O preço não pode ser negativo.");
    }

    [Fact]
    public async Task Nome_duplicado_retorna_409_com_codigo_estavel()
    {
        var client = Owner(Guid.CreateVersion7());
        await client.PostAsJsonAsync(Url, new { name = "Coca-Cola 2L", price = 12m });

        var response = await client.PostAsJsonAsync(Url, new { name = "coca-cola 2l", price = 12m });

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await response.Content.ReadAsStringAsync()).ShouldContain("template.item.name_duplicated");
    }

    [Fact]
    public async Task Mesmo_nome_em_tenants_diferentes_e_permitido()
    {
        (await Owner(Guid.CreateVersion7()).PostAsJsonAsync(Url, new { name = "Açaí 500ml", price = 20m })).StatusCode.ShouldBe(HttpStatusCode.Created);
        (await Owner(Guid.CreateVersion7()).PostAsJsonAsync(Url, new { name = "Açaí 500ml", price = 22m })).StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Sem_token_retorna_401()
    {
        (await fixture.Factory.CreateClient().GetAsync(Url)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Sem_permissao_de_escrita_retorna_403()
    {
        var reader = fixture.Factory.ClientFor(Guid.CreateVersion7(), TemplatePermissions.ItemsRead);

        (await reader.GetAsync(Url)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await reader.PostAsJsonAsync(Url, new { name = "X", price = 1m })).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }
}

[Collection(ApiCollection.Name)]
public sealed class IdempotencyTests(ApiFixture fixture)
{
    [Fact]
    public async Task Mesma_chave_repete_a_resposta_sem_criar_de_novo()
    {
        var client = fixture.Factory.ClientFor(Guid.CreateVersion7(), "*");
        var key = Guid.NewGuid().ToString();

        async Task<HttpResponseMessage> Post(object body)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/template/items") { Content = JsonContent.Create(body) };
            request.Headers.Add("Idempotency-Key", key);
            return await client.SendAsync(request);
        }

        var first = await Post(new { name = "Pastel de carne", price = 8m });
        var second = await Post(new { name = "Pastel de carne", price = 8m });

        first.StatusCode.ShouldBe(HttpStatusCode.Created);
        second.StatusCode.ShouldBe(HttpStatusCode.Created);
        second.Headers.GetValues("Idempotent-Replayed").ShouldContain("true");
        (await second.Content.ReadFromJsonAsync<Guid>()).ShouldBe(await first.Content.ReadFromJsonAsync<Guid>());

        var reused = await Post(new { name = "Outro corpo", price = 9m });
        reused.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await reused.Content.ReadAsStringAsync()).ShouldContain("idempotency.key_reused");
    }
}
