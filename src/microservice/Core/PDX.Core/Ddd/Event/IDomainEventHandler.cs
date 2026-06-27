using PDX.Core.Results;

namespace PDX.Core.Ddd;

public interface IDomainEventHandler<in TEvent> where TEvent : IDomainEvent
{
    Task<Result> HandleAsync(TEvent domainEvent);
}
