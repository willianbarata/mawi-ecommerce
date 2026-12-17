using Microsoft.Extensions.DependencyInjection;
using Mawi.Application.Abstractions;
using Quartz;

namespace Mawi.Infrastructure.Jobs;

/// <summary>
/// Base para jobs agendados que rodam no contexto de um tenant (F0-BE-11).
/// O tenant vai no JobDataMap (<see cref="TenantKey"/>) e é restaurado num escopo novo de DI,
/// garantindo filtro global e RLS também fora de requisições HTTP.
/// </summary>
public abstract class TenantJob(IServiceScopeFactory scopeFactory) : IJob
{
    public const string TenantKey = "tenant_id";

    public async Task Execute(IJobExecutionContext context)
    {
        var raw = context.MergedJobDataMap.GetString(TenantKey);
        if (!Guid.TryParse(raw, out var tenantId))
        {
            throw new JobExecutionException($"Job {GetType().Name} agendado sem {TenantKey}.");
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantContextSetter>().SetTenant(tenantId);
        await ExecuteForTenant(scope.ServiceProvider, tenantId, context.CancellationToken);
    }

    protected abstract Task ExecuteForTenant(IServiceProvider services, Guid tenantId, CancellationToken cancellationToken);

    /// <summary>Cria o gatilho de um job para um tenant específico.</summary>
    public static ITrigger TriggerFor<TJob>(Guid tenantId, string cron)
        where TJob : TenantJob =>
        TriggerBuilder.Create()
            .ForJob(JobKey.Create(typeof(TJob).Name))
            .WithIdentity($"{typeof(TJob).Name}:{tenantId}")
            .UsingJobData(TenantKey, tenantId.ToString())
            .WithCronSchedule(cron, x => x.InTimeZone(TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo")))
            .Build();
}

/// <summary>
/// Job global da plataforma (sem tenant), ex.: reconciliação que percorre todos os tenants
/// e cria um escopo por tenant ao processar cada um.
/// </summary>
public abstract class PlatformJob : IJob
{
    public abstract Task Execute(IJobExecutionContext context);
}
