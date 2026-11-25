using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Orbe.Api.IntegrationTests.Infrastructure;

namespace Orbe.Api.IntegrationTests.TenantIsolation;

/// <summary>
/// Cenário de isolamento: o tenant A cria dados e o tenant B tenta ler/alterar.
/// Cada módulo registra cenários cobrindo TODOS os seus endpoints (docs/10 §6.3, camada 3).
/// </summary>
public sealed record IsolationScenario(
    string Method,
    string RoutePattern,
    Func<HttpClient, Task<string>> ArrangeAsTenantA,
    Func<HttpClient, string, Task<HttpResponseMessage>> ActAsTenantB,
    Func<HttpResponseMessage, Task> AssertBlocked);

public static class IsolationScenarios
{
    private static async Task<string> CreateTemplateItem(HttpClient a)
    {
        var response = await a.PostAsJsonAsync("/api/v1/template/items", new { name = $"Item {Guid.NewGuid():N}", price = 10m });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<Guid>()).ToString();
    }

    private static Task Is404(HttpResponseMessage r)
    {
        r.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        return Task.CompletedTask;
    }

    private static async Task ListDoesNotContain(HttpResponseMessage r, string id)
    {
        r.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await r.Content.ReadAsStringAsync()).ShouldNotContain(id);
    }

    /// <summary>Registro central. Endpoint novo sem cenário faz o teste de cobertura falhar.</summary>
    public static IReadOnlyList<IsolationScenario> All { get; } =
    [
        new("GET", "/api/v1/template/items/", CreateTemplateItem,
            (b, _) => b.GetAsync("/api/v1/template/items?pageSize=200"),
            r => Task.CompletedTask), // conteúdo verificado no teste específico abaixo
        new("GET", "/api/v1/template/items/{id:guid}", CreateTemplateItem, (b, id) => b.GetAsync($"/api/v1/template/items/{id}"), Is404),
        new("PUT", "/api/v1/template/items/{id:guid}", CreateTemplateItem, (b, id) => b.PutAsJsonAsync($"/api/v1/template/items/{id}", new { name = "Invasão", price = 1m }), Is404),
        new("DELETE", "/api/v1/template/items/{id:guid}", CreateTemplateItem, (b, id) => b.DeleteAsync($"/api/v1/template/items/{id}"), Is404),
        new("POST", "/api/v1/template/items/", CreateTemplateItem,
            (b, _) => b.PostAsJsonAsync("/api/v1/template/items", new { name = "Criado pelo B", price = 1m }),
            r =>
            {
                r.StatusCode.ShouldBe(HttpStatusCode.Created); // cria no próprio tenant B, nunca no A
                return Task.CompletedTask;
            }),
    ];

    public static Task AssertListIsolated(HttpResponseMessage r, string id) => ListDoesNotContain(r, id);
}

[Collection(ApiCollection.Name)]
public sealed class TenantIsolationSuite(ApiFixture fixture)
{
    public static TheoryData<string, string> Scenarios()
    {
        var data = new TheoryData<string, string>();
        foreach (var s in IsolationScenarios.All)
        {
            data.Add(s.Method, s.RoutePattern);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Scenarios))]
    public async Task Tenant_B_nao_acessa_dados_do_tenant_A(string method, string route)
    {
        var scenario = IsolationScenarios.All.Single(s => s.Method == method && s.RoutePattern == route);
        var a = fixture.Factory.ClientFor(Guid.CreateVersion7(), "*");
        var b = fixture.Factory.ClientFor(Guid.CreateVersion7(), "*");

        var id = await scenario.ArrangeAsTenantA(a);
        var response = await scenario.ActAsTenantB(b, id);
        await scenario.AssertBlocked(response);

        if (method == "GET" && !route.Contains('{', StringComparison.Ordinal))
        {
            await IsolationScenarios.AssertListIsolated(response, id);
        }

        // O dado do A continua intacto e visível para o A.
        if (route.Contains('{', StringComparison.Ordinal))
        {
            var check = await a.GetAsync(route.Replace("{id:guid}", id, StringComparison.Ordinal));
            check.StatusCode.ShouldBe(HttpStatusCode.OK);
            (await check.Content.ReadAsStringAsync()).ShouldNotContain("Invasão");
        }
    }

    /// <summary>F0-QA-03: todo endpoint da API precisa de cenário de isolamento (ou ser público/infra).</summary>
    [Fact]
    public void Todo_endpoint_da_api_tem_cenario_de_isolamento()
    {
        var endpoints = fixture.Factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText?.StartsWith("/api/v1/", StringComparison.Ordinal) == true)
            .Where(e => e.RoutePattern.RawText?.StartsWith("/api/v1/public/", StringComparison.Ordinal) != true)
            .SelectMany(e => (e.Metadata.GetMetadata<Microsoft.AspNetCore.Routing.HttpMethodMetadata>()?.HttpMethods ?? ["*"])
                .Select(m => (Method: m, Route: e.RoutePattern.RawText!)))
            .ToList();

        endpoints.ShouldNotBeEmpty();
        var missing = endpoints
            .Where(e => !IsolationScenarios.All.Any(s => s.Method == e.Method && s.RoutePattern == e.Route))
            .Select(e => $"{e.Method} {e.Route}")
            .ToList();

        missing.ShouldBeEmpty("Endpoints sem cenário de isolamento de tenant: " + string.Join(", ", missing));
    }

    /// <summary>F0-QA-04: toda tabela com tenant_id tem RLS habilitado e forçado.</summary>
    [Fact]
    public async Task Toda_tabela_com_tenant_id_tem_rls_forcado()
    {
        string[] infrastructureTables = ["outbox_messages", "idempotency_records"];
        var connectionString = fixture.Factory.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<Orbe.Infrastructure.Persistence.DatabaseOptions>>().Value.ConnectionString;

        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT n.nspname || '.' || c.relname, c.relrowsecurity, c.relforcerowsecurity
            FROM pg_class c
            JOIN pg_namespace n ON n.oid = c.relnamespace
            JOIN pg_attribute a ON a.attrelid = c.oid AND a.attname = 'tenant_id' AND NOT a.attisdropped
            WHERE c.relkind = 'r' AND n.nspname NOT IN ('pg_catalog', 'information_schema')
            """;
        var tables = new List<(string Name, bool Rls, bool Forced)>();
        await using (var reader = await command.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                tables.Add((reader.GetString(0), reader.GetBoolean(1), reader.GetBoolean(2)));
            }
        }

        var business = tables.Where(t => !infrastructureTables.Contains(t.Name.Split('.')[1])).ToList();
        business.ShouldNotBeEmpty();
        var unprotected = business.Where(t => !t.Rls || !t.Forced).Select(t => t.Name).ToList();
        unprotected.ShouldBeEmpty("Tabelas sem RLS forçado: " + string.Join(", ", unprotected));
    }
}
