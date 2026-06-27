namespace PDX.Core.Ddd;

// Marker for in-process domain events. Dispatched by the DomainEventRunner BEFORE SaveChanges, in the
// same transaction. A handler may translate one into an integration event collected in the
// IIntegrationEventStore, which the DbContext publishes AFTER commit.
public interface IDomainEvent
{
}
