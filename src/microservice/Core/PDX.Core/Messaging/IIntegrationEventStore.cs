using PDX.Core.Contracts;

namespace PDX.Core.Messaging;

// Scoped, in-memory collector for integration events. Domain-event handlers ADD events here during the
// unit of work (before SaveChanges); the DbContext flushes them to the bus AFTER commit
// (publish-after-commit). Swapping this for a DB-backed store later turns it into a true Outbox without
// touching handlers.
public interface IIntegrationEventStore
{
    void AddEvent(IIntegrationEventModel integrationEvent);
    IReadOnlyCollection<IIntegrationEventModel> GetAll();
}

public sealed class InMemoryIntegrationEventStore : IIntegrationEventStore
{
    private readonly List<IIntegrationEventModel> _events = new();

    public void AddEvent(IIntegrationEventModel integrationEvent) => _events.Add(integrationEvent);

    public IReadOnlyCollection<IIntegrationEventModel> GetAll() => _events;
}
