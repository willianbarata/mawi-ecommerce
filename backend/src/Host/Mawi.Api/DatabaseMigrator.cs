using Microsoft.EntityFrameworkCore;
using Mawi.Infrastructure.Idempotency;
using Mawi.Web.Modules;

namespace Mawi.Api;

/// <summary>
/// Aplica as migrações de infraestrutura e de todos os módulos com o usuário de migração.
/// Em produção roda como job separado antes do deploy (docs/60 §4.2).
/// </summary>
public static class DatabaseMigrator
{
    public static async Task RunAsync(IServiceProvider services, IReadOnlyList<IModule> modules, ILogger logger, CancellationToken cancellationToken = default)
    {
        await using var scope = services.CreateAsyncScope();
        var idempotency = scope.ServiceProvider.GetRequiredService<IdempotencyDbContext>();
        logger.LogInformation("Migrando schema {Schema}", IdempotencyDbContext.Schema);
        await idempotency.Database.MigrateAsync(cancellationToken);

        foreach (var migrator in modules.OfType<IModuleMigrator>())
        {
            logger.LogInformation("Migrando módulo {Module}", migrator.Code);
            await migrator.MigrateAsync(scope.ServiceProvider, cancellationToken);
        }

        logger.LogInformation("Migrações concluídas");
    }
}
