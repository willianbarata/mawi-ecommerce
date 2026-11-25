using Microsoft.Extensions.DependencyInjection;
using Orbe.Application.Abstractions;
using Orbe.Application.Events;
using Orbe.Infrastructure.MultiTenancy;
using Orbe.Infrastructure.Outbox;
using Orbe.SharedKernel.Time;

namespace Orbe.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddOrbeInfrastructure(this IServiceCollection services)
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
