using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Mawi.Application.Abstractions;
using Mawi.SharedKernel.Time;

namespace Mawi.Infrastructure.Jobs;

/// <summary>
/// Executa as <see cref="ITenantRoutine"/> de todos os módulos para cada empresa ativa (F0-BE-11): a cada minuto
/// confere o que venceu, cria um escopo com o tenant e roda; uma falha numa empresa não impede as outras.
/// Ligado no Worker (e na API só com Jobs:Enabled=true, para desenvolvimento local).
/// </summary>
public sealed class TenantRoutinesBackgroundService(IServiceScopeFactory scopeFactory, ILogger<TenantRoutinesBackgroundService> logger) : BackgroundService
{
    private static readonly TimeSpan Tick = TimeSpan.FromMinutes(1);
    private readonly ConcurrentDictionary<(Guid Tenant, string Routine), DateTimeOffset> _lastRun = new();

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RunDueAsync(stoppingToken);
                await Task.Delay(Tick, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Falha ao executar as rotinas por empresa.");
            }
        }
    }

    /// <summary>Roda as rotinas vencidas de todas as empresas ativas e devolve quantas execuções houve.</summary>
    public async Task<int> RunDueAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<Guid> tenants;
        await using (var scope = scopeFactory.CreateAsyncScope())
        {
            tenants = await scope.ServiceProvider.GetRequiredService<IActiveTenantDirectory>().ListActiveAsync(cancellationToken);
        }

        return await RunForTenantsAsync(tenants, cancellationToken);
    }

    /// <summary>Roda as rotinas vencidas (ou todas, com <paramref name="force"/>) das empresas informadas.</summary>
    public async Task<int> RunForTenantsAsync(IEnumerable<Guid> tenants, CancellationToken cancellationToken, bool force = false)
    {
        DateTimeOffset now;
        await using (var scope = scopeFactory.CreateAsyncScope())
        {
            now = scope.ServiceProvider.GetRequiredService<IClock>().UtcNow;
        }

        var runs = 0;
        foreach (var tenant in tenants)
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<ITenantContextSetter>().SetTenant(tenant);
            foreach (var routine in scope.ServiceProvider.GetServices<ITenantRoutine>())
            {
                var key = (tenant, routine.Name);
                if (!force && _lastRun.TryGetValue(key, out var last) && now - last < routine.Interval)
                {
                    continue;
                }

                _lastRun[key] = now;
                try
                {
                    // Cada rotina num escopo próprio: um SaveChanges com erro não contamina a próxima.
                    await using var routineScope = scopeFactory.CreateAsyncScope();
                    routineScope.ServiceProvider.GetRequiredService<ITenantContextSetter>().SetTenant(tenant);
                    var own = routineScope.ServiceProvider.GetServices<ITenantRoutine>().First(r => r.Name == routine.Name);
                    await own.RunAsync(cancellationToken);
                    runs++;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Rotina {Routine} falhou para a empresa {Tenant}.", routine.Name, tenant);
                }
            }
        }

        return runs;
    }
}
