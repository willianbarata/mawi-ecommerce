using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Orbe.Infrastructure.MultiTenancy;

namespace Orbe.Infrastructure.Persistence;

public sealed class DatabaseOptions
{
    public const string Section = "Database";

    /// <summary>Conexão do usuário da aplicação (orbe_app: sem BYPASSRLS, não é dono das tabelas).</summary>
    public string ConnectionString { get; set; } = string.Empty;

    /// <summary>Conexão do usuário de migrações (orbe_migrator: dono dos schemas).</summary>
    public string MigrationsConnectionString { get; set; } = string.Empty;
}

public static class ModuleDbContextRegistration
{
    /// <summary>Registra o DbContext de um módulo com as convenções da plataforma.</summary>
    public static IServiceCollection AddModuleDbContext<TContext>(this IServiceCollection services, string schema, Func<IServiceProvider, string> connectionString)
        where TContext : ModuleDbContext
    {
        services.AddDbContext<TContext>((sp, options) =>
        {
            options
                .UseNpgsql(connectionString(sp), npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history", schema))
                .UseSnakeCaseNamingConvention()
                .AddInterceptors(sp.GetRequiredService<TenantConnectionInterceptor>());
        });

        return services;
    }
}
