namespace PDX.Core.Contracts;

public interface IIntegrationEventModel
{
    Guid EventId { get; }        // dedup key — the consumer Inbox rejects a repeat
    string? CorrelationId { get; } // one booking's journey across services + the bus
    DateTimeOffset OccurredAt { get; }
    int Version { get; }
}

public abstract record IntegrationEvent : IIntegrationEventModel
{
    public Guid EventId { get; init; } = Guid.NewGuid();
    public string? CorrelationId { get; init; }
    public DateTimeOffset OccurredAt { get; init; } = DateTimeOffset.UtcNow;
    public int Version { get; init; } = 1;
}
