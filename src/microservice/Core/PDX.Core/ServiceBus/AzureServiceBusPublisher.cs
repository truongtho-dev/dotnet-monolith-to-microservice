using System.Text.Json;
using Azure.Messaging.ServiceBus;
using Microsoft.Extensions.Options;
using PDX.Core.Contracts;
using PDX.Core.Messaging;

namespace PDX.Core.ServiceBus;

public sealed class AzureServiceBusPublisher : IServiceBusPublisher, IAsyncDisposable
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private readonly ServiceBusSender _sender;

    public AzureServiceBusPublisher(ServiceBusClient client, IOptions<ServiceBusOptions> options)
        => _sender = client.CreateSender(options.Value.PublishTopic); // publish to this app's own topic

    public Task PublishAsync(IIntegrationEventModel integrationEvent, CancellationToken cancellationToken = default)
    {
        var payload = JsonSerializer.Serialize(integrationEvent, integrationEvent.GetType(), Json);
        return _sender.SendMessageAsync(
            Build(integrationEvent.GetType().Name, payload, integrationEvent.EventId, integrationEvent.CorrelationId),
            cancellationToken);
    }

    private static ServiceBusMessage Build(string eventName, string payload, Guid eventId, string? correlationId)
    {
        var message = new ServiceBusMessage(payload)
        {
            MessageId = eventId.ToString(),
            ContentType = "application/json",
            Subject = eventName,
            CorrelationId = correlationId,
        };
        message.ApplicationProperties["eventName"] = eventName; // used by the subscription SQL filter
        return message;
    }

    public ValueTask DisposeAsync() => _sender.DisposeAsync();
}
