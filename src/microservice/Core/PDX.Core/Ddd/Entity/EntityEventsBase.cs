namespace PDX.Core.Ddd;

// Holds the domain events raised by an entity (single list). The DomainEventRunner collects and
// dispatches them before SaveChanges.
public abstract class EntityEventsBase : EntityBase
{
    private readonly List<IDomainEvent> _domainEvents = new();

    protected EntityEventsBase() { }

    protected EntityEventsBase(Guid id) : base(id) { }

    public void AddEvent(IDomainEvent domainEvent) => _domainEvents.Add(domainEvent);

    public ICollection<IDomainEvent> GetDomainEventsThenClear()
    {
        var result = _domainEvents.ToList();
        _domainEvents.Clear();
        return result;
    }
}
