using PDX.Core.Contracts;

namespace PDX.Core.Messaging;

public interface IServiceBusPublisher
{
    Task PublishAsync(IIntegrationEventModel integrationEvent, CancellationToken cancellationToken = default);
}
