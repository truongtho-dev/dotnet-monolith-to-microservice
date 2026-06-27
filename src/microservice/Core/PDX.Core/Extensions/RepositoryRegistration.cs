using System.Reflection;
using PDX.Core.Ddd;

namespace Microsoft.Extensions.DependencyInjection;

// Central, convention-based registration for repositories: scan the assemblies and register each
// IRepository<T> implementation against its specific repository interface (e.g. IBookingRepository ->
// BookingRepository), scoped. Adding a repository = no DI edit.
public static class RepositoryRegistration
{
    public static IServiceCollection AddRepositories(this IServiceCollection services, params Assembly[] assemblies)
    {
        var openRepository = typeof(IRepository<>);

        var implementations = assemblies.SelectMany(a => a.GetTypes())
            .Where(t => t is { IsAbstract: false, IsInterface: false }
                        && t.GetInterfaces().Any(i => i.IsGenericType && i.GetGenericTypeDefinition() == openRepository));

        foreach (var implementation in implementations)
        {
            // Register against the specific repository interface(s) that derive from IRepository<T>,
            // not the raw IRepository<T> itself.
            var serviceInterfaces = implementation.GetInterfaces().Where(i =>
                !(i.IsGenericType && i.GetGenericTypeDefinition() == openRepository)
                && i.GetInterfaces().Any(x => x.IsGenericType && x.GetGenericTypeDefinition() == openRepository));

            foreach (var serviceInterface in serviceInterfaces)
                services.AddScoped(serviceInterface, implementation);
        }

        return services;
    }
}
