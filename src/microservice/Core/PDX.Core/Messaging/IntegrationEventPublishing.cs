using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace PDX.Core.Messaging;

// Shared publish-after-commit routine: walk the collected integration events and publish each to the
// bus. A publish failure is logged, not rethrown — the state is already committed; the rare lost event
// is recovered via the replay endpoint. Used by the Booking DbContext (produce path) and the legacy
// monolith's publishing-save-changes adapter (consume path), so the behaviour is defined once.
public static class IntegrationEventPublishing
{
    public static async Task PublishCollectedAsync(
        this IIntegrationEventStore store,
        IServiceBusPublisher publisher,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        foreach (var integrationEvent in store.GetAll())
        {
            var eventType = integrationEvent.GetType();
            var payload = JsonSerializer.Serialize(integrationEvent, eventType);
            try
            {
                await publisher.PublishAsync(integrationEvent, cancellationToken);
                logger.LogInformation("Published {EventType} eventId={EventId} correlationId={CorrelationId} payload={Payload}",
                    eventType.Name, integrationEvent.EventId, integrationEvent.CorrelationId, payload);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Failed to publish {EventType} eventId={EventId} payload={Payload}; state committed, recover via replay.",
                    eventType.Name, integrationEvent.EventId, payload);
            }
        }
    }
}
