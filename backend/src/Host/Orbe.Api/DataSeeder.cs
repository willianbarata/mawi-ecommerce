using Orbe.Application.Abstractions;
using Orbe.Web.Modules;

namespace Orbe.Api;

/// <summary>Comando de seed: <c>dotnet run -- seed --tenant &lt;guid&gt; --profile pizzaria</c>.</summary>
public static class DataSeeder
{
    public static async Task RunAsync(IServiceProvider services, string[] args, ILogger logger, CancellationToken cancellationToken = default)
    {
        var tenantArg = ArgValue(args, "--tenant");
        var profile = ArgValue(args, "--profile") ?? "pizzaria";
        var tenantId = Guid.TryParse(tenantArg, out var parsed) ? parsed : Guid.CreateVersion7();

        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantContextSetter>().SetTenant(tenantId);
        foreach (var seeder in scope.ServiceProvider.GetServices<ISeeder>())
        {
            logger.LogInformation("Seed do módulo {Module} para o tenant {TenantId} (perfil {Profile})", seeder.Module, tenantId, profile);
            await seeder.SeedAsync(scope.ServiceProvider, tenantId, profile, cancellationToken);
        }

        logger.LogInformation("Seed concluído. Tenant: {TenantId}", tenantId);
    }

    private static string? ArgValue(string[] args, string name)
    {
        var index = Array.FindIndex(args, a => string.Equals(a, name, StringComparison.OrdinalIgnoreCase));
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }
}
