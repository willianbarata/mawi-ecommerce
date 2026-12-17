using Microsoft.Extensions.DependencyInjection;
using Mawi.Application.Abstractions;
using Mawi.Application.Events;
using Mawi.Infrastructure.MultiTenancy;
using Mawi.Infrastructure.Outbox;
using Mawi.SharedKernel.Time;

namespace Mawi.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddMawiInfrastructure(this IServiceCollection services)
    {
        services.AddSingleton<IClock, SystemClock>();
        services.AddScoped<TenantContext>();
        services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<TenantContext>());
        services.AddScoped<ITenantContextSetter>(sp => sp.GetRequiredService<TenantContext>());
        services.AddScoped<TenantConnectionInterceptor>();
        services.AddScoped<EventBus>();
        services.AddScoped<IEventBus>(sp => sp.GetRequiredService<EventBus>());
        return services;
    }
}
