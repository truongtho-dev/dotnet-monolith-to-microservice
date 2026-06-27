namespace PDX.Core.Ddd;

public abstract class AggregateRoot : EntityEventsBase
{
    protected AggregateRoot() { }

    protected AggregateRoot(Guid id) : base(id) { }
}
