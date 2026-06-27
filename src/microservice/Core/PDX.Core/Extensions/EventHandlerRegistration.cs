using System.Reflection;
using PDX.Core.Ddd;
using PDX.Core.Messaging;

namespace Microsoft.Extensions.DependencyInjection;

// Central, convention-based registration so handlers never need to be wired one-by-one: scan the given
// assemblies and register every IDomainEventHandler<T> and IIntegrationEventHandler implementation.
public static class EventHandlerRegistration
{
    public static IServiceCollection AddDomainEventHandlers(this IServiceCollection services, params Assembly[] assemblies)
    {
        var openInterface = typeof(IDomainEventHandler<>);
        foreach (var type in ConcreteTypes(assemblies))
            foreach (var closedInterface in type.GetInterfaces()
                         .Where(i => i.IsGenericType && i.GetGenericTypeDefinition() == openInterface))
                services.AddScoped(closedInterface, type);
        return services;
    }

    public static IServiceCollection AddIntegrationEventHandlers(this IServiceCollection services, params Assembly[] assemblies)
    {
        foreach (var type in ConcreteTypes(assemblies).Where(t => typeof(IIntegrationEventHandler).IsAssignableFrom(t)))
            services.AddScoped(typeof(IIntegrationEventHandler), type);
        return services;
    }

    private static IEnumerable<Type> ConcreteTypes(Assembly[] assemblies)
        => assemblies.SelectMany(a => a.GetTypes())
                     .Where(t => t is { IsAbstract: false, IsInterface: false });
}
