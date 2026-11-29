using Npgsql;
using Orbe.Infrastructure.Persistence;
using Shouldly;

namespace Orbe.Infrastructure.IntegrationTests;

/// <summary>Teto do pool de conexões (achado no teste de carga F9-QA-02). Sem banco.</summary>
public sealed class ConnectionPoolTests
{
    [Fact]
    public void Sem_tamanho_explicito_usa_o_teto_da_plataforma()
    {
        var cs = ModuleDbContextRegistration.WithPoolLimit("Host=db;Database=orbe;Username=app;Password=x");
        new NpgsqlConnectionStringBuilder(cs).MaxPoolSize.ShouldBe(ModuleDbContextRegistration.DefaultMaxPoolSize);
    }

    [Fact]
    public void Tamanho_explicito_na_cadeia_de_conexao_e_respeitado()
    {
        var cs = ModuleDbContextRegistration.WithPoolLimit("Host=db;Database=orbe;Username=app;Password=x;Maximum Pool Size=80");
        new NpgsqlConnectionStringBuilder(cs).MaxPoolSize.ShouldBe(80);
    }
}
