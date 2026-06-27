using System.Reflection;
using PDX.Core.Application;

namespace Microsoft.Extensions.DependencyInjection;

// Central, convention-based registration for application services: scan the assemblies and register
// every IAppService implementation against its own service interface (scoped). No per-service wiring.
public static class AppServiceRegistration
{
    public static IServiceCollection AddAppServices(this IServiceCollection services, params Assembly[] assemblies)
    {
        var marker = typeof(IAppService);
        var implementations = assemblies.SelectMany(a => a.GetTypes())
            .Where(t => t is { IsAbstract: false, IsInterface: false } && marker.IsAssignableFrom(t));

        foreach (var implementation in implementations)
            foreach (var serviceInterface in implementation.GetInterfaces()
                         .Where(i => i != marker && marker.IsAssignableFrom(i)))
                services.AddScoped(serviceInterface, implementation);

        return services;
    }
}
