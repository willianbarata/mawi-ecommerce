using System.Reflection;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using Mawi.Application.Behaviors;
using Mawi.Application.Events;
using Mawi.Application.Messaging;

namespace Mawi.Application;

public static class DependencyInjection
{
    /// <summary>Registra o dispatcher e os behaviors padrão (log → validação → handler).</summary>
    public static IServiceCollection AddMawiApplication(this IServiceCollection services)
    {
        services.AddScoped<IDispatcher, Dispatcher>();
        services.AddScoped(typeof(IPipelineBehavior<,>), typeof(LoggingBehavior<,>));
        services.AddScoped(typeof(IPipelineBehavior<,>), typeof(ValidationBehavior<,>));
        return services;
    }

    /// <summary>
    /// Registra handlers (comandos, consultas, eventos) e validadores de um assembly de módulo.
    /// </summary>
    public static IServiceCollection AddHandlersFromAssembly(this IServiceCollection services, Assembly assembly)
    {
        Type[] openTypes =
        [
            typeof(IRequestHandler<,>),
            typeof(IDomainEventHandler<>),
            typeof(IIntegrationEventHandler<>),
        ];

        foreach (var type in assembly.GetTypes().Where(t => t is { IsAbstract: false, IsInterface: false, IsGenericTypeDefinition: false }))
        {
            foreach (var iface in type.GetInterfaces().Where(i => i.IsGenericType && openTypes.Contains(i.GetGenericTypeDefinition())))
            {
                services.AddScoped(iface, type);
            }
        }

        services.AddValidatorsFromAssembly(assembly, ServiceLifetime.Scoped, includeInternalTypes: true);
        return services;
    }
}
