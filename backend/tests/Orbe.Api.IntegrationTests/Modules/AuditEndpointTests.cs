using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Npgsql;
using Orbe.Api.IntegrationTests.Infrastructure;
using Orbe.Infrastructure.Persistence;

namespace Orbe.Api.IntegrationTests.Modules;

[Collection(ApiCollection.Name)]
public sealed class AuditEndpointTests(ApiFixture fixture)
{
    private sealed record Session(string AccessToken, Guid TenantId);

    private sealed record Entry(string Action, string EntityType, string Summary);

    private sealed record Page(List<Entry> Items, long TotalCount);

    private sealed record Role(Guid Id, string? SystemCode);

    [Fact]
    public async Task Login_e_alteracoes_de_equipe_ficam_na_trilha_de_auditoria()
    {
        var email = $"audit{Guid.NewGuid():N}@teste.com.br";
        await fixture.Factory.CreateTenantWithOwnerAsync(email);
        var login = await fixture.Factory.CreateClient().PostAsJsonAsync("/api/v1/auth/login", new { login = email, password = "Senha123" });
        var session = (await login.Content.ReadFromJsonAsync<Session>())!;
        var client = fixture.Factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);

        var cashier = (await client.GetFromJsonAsync<List<Role>>("/api/v1/identity/roles"))!.Single(r => r.SystemCode == "cashier");
        await client.PostAsJsonAsync("/api/v1/identity/members", new { name = "Caixa Auditado", email = $"c{Guid.NewGuid():N}@x.com", password = "Caixa1234", roleIds = new[] { cashier.Id } });

        var page = await client.GetFromJsonAsync<Page>("/api/v1/audit/entries");
        page!.Items.Select(e => e.Action).ShouldContain("auth.login");
        page.Items.ShouldContain(e => e.Action == "identity.member_added" && e.Summary.Contains("Caixa Auditado"));

        var filtered = await client.GetFromJsonAsync<Page>("/api/v1/audit/entries?action=auth.login");
        filtered!.Items.ShouldAllBe(e => e.Action == "auth.login");
    }

    [Fact]
    public async Task Trilha_de_auditoria_nao_pode_ser_alterada_nem_apagada_pela_aplicacao()
    {
        var connectionString = fixture.Factory.Services.GetRequiredService<IOptions<DatabaseOptions>>().Value.ConnectionString;
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();

        foreach (var sql in new[] { "UPDATE audit.entries SET summary = 'x'", "DELETE FROM audit.entries" })
        {
            await using var command = connection.CreateCommand();
            command.CommandText = sql;
            var ex = await Should.ThrowAsync<PostgresException>(() => command.ExecuteNonQueryAsync());
            ex.SqlState.ShouldBe("42501"); // permission denied
        }
    }
}
