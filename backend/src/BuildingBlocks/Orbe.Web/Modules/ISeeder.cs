namespace Orbe.Web.Modules;

/// <summary>
/// Dados de exemplo/iniciais de um módulo para um tenant e um perfil de negócio
/// (F0-BE-13; perfis em docs/01-segmentos-perfis.md). Deve ser idempotente.
/// O contexto de tenant já vem definido no escopo.
/// </summary>
public interface ISeeder
{
    string Module { get; }

    Task SeedAsync(IServiceProvider services, Guid tenantId, string profile, CancellationToken cancellationToken);
}
