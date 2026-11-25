using Orbe.Testing;

namespace Orbe.Api.IntegrationTests.Infrastructure;

/// <summary>Um container PostgreSQL + uma API migrada, compartilhados por todos os testes do assembly.</summary>
public sealed class ApiFixture : IAsyncLifetime
{
    public PostgresFixture Postgres { get; } = new();

    public ApiFactory Factory { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        await Postgres.InitializeAsync();
        Factory = await ApiFactory.CreateAsync(Postgres);
    }

    public async Task DisposeAsync()
    {
        await Factory.DisposeAsync();
        await Postgres.DisposeAsync();
    }
}

[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<ApiFixture>
{
    public const string Name = "api";
}
