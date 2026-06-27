using System.Reflection;
using Azure.Messaging.ServiceBus;
using Azure.Messaging.ServiceBus.Administration;
using Microsoft.Extensions.Configuration;
using PDX.Core.Messaging;
using PDX.Core.ServiceBus;

namespace Microsoft.Extensions.DependencyInjection;

// One-call registration of the shared Azure Service Bus transport, reused by the Booking microservice and
// the legacy monolith adapter. Registers the client, publisher, topology initializer, options, the scoped
// in-memory integration-event store, the integration-event handlers found in handlerAssemblies, and the
// hosted consumer. Each caller still registers its own IPublishingSaveChanges (the commit+publish seam).
public static class ServiceBusTransportRegistration
{
    public static IServiceCollection AddServiceBusTransport(
        this IServiceCollection services, IConfiguration configuration, params Assembly[] handlerAssemblies)
    {
        services.Configure<ServiceBusOptions>(configuration.GetSection(ServiceBusOptions.SectionName));
        var connectionString = configuration.GetSection(ServiceBusOptions.SectionName)["ConnectionString"];

        services.AddSingleton(_ => new ServiceBusClient(connectionString));
        services.AddSingleton(_ => new ServiceBusAdministrationClient(connectionString));
        services.AddSingleton<ServiceBusInitializer>();
        services.AddSingleton<IServiceBusPublisher, AzureServiceBusPublisher>();

        services.AddScoped<IIntegrationEventStore, InMemoryIntegrationEventStore>();
        services.AddIntegrationEventHandlers(handlerAssemblies);

        services.AddHostedService<ServiceBusConsumer>();
        return services;
    }
}
