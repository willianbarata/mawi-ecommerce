using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace Orbe.Testing;

/// <summary>
/// PostgreSQL real em container (nunca InMemory/SQLite — docs/60 §1.1), com os mesmos papéis
/// de produção: <c>orbe_app</c> (sem BYPASSRLS, não é dono) e o admin fazendo o papel de migrador.
/// Cada teste pode criar um banco isolado com <see cref="CreateDatabaseAsync"/>.
/// </summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    public const string AppRole = "orbe_app";
    public const string AppPassword = "orbe_app_test";

    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder()
        .WithImage("postgres:17-alpine")
        .WithUsername("orbe_admin")
        .WithPassword("orbe_admin_test")
        .WithDatabase("postgres")
        .Build();

    private int _databaseCounter;

    public string AdminConnectionString => _container.GetConnectionString();

    public async Task InitializeAsync()
    {
        await _container.StartAsync();
        await using var connection = new NpgsqlConnection(AdminConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = $"CREATE ROLE {AppRole} LOGIN PASSWORD '{AppPassword}' NOSUPERUSER NOBYPASSRLS;";
        await command.ExecuteNonQueryAsync();
    }

    public Task DisposeAsync() => _container.DisposeAsync().AsTask();

    /// <summary>Cria um banco novo e retorna (conexão admin/migrador, conexão da aplicação).</summary>
    public async Task<TestDatabase> CreateDatabaseAsync(string prefix = "test")
    {
        var raw = $"{prefix}_{Interlocked.Increment(ref _databaseCounter)}_{Guid.NewGuid():N}".ToLowerInvariant();
        var name = raw.Length > 40 ? raw[..40] : raw;
        await using (var connection = new NpgsqlConnection(AdminConnectionString))
        {
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = $"CREATE DATABASE \"{name}\"; GRANT CONNECT ON DATABASE \"{name}\" TO {AppRole};";
            await command.ExecuteNonQueryAsync();
        }

        var admin = new NpgsqlConnectionStringBuilder(AdminConnectionString) { Database = name }.ConnectionString;
        var app = new NpgsqlConnectionStringBuilder(AdminConnectionString)
        {
            Database = name,
            Username = AppRole,
            Password = AppPassword,
        }.ConnectionString;

        await using (var connection = new NpgsqlConnection(admin))
        {
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = "CREATE EXTENSION IF NOT EXISTS pg_trgm; CREATE EXTENSION IF NOT EXISTS unaccent; CREATE EXTENSION IF NOT EXISTS btree_gist;";
            await command.ExecuteNonQueryAsync();
        }

        return new TestDatabase(name, admin, app);
    }
}

public sealed record TestDatabase(string Name, string AdminConnectionString, string AppConnectionString);

/// <summary>
/// Nome da coleção. O xUnit exige que a [CollectionDefinition] fique no próprio assembly de
/// testes: cada projeto declara <c>[CollectionDefinition(PostgresCollection.Name)] class X : ICollectionFixture&lt;PostgresFixture&gt;</c>.
/// </summary>
public static class PostgresCollection
{
    public const string Name = "postgres";
}
