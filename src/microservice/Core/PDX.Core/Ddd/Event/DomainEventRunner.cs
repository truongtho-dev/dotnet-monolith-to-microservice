using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PDX.Core.Results;

namespace PDX.Core.Ddd;

// Dispatches the domain events of all tracked entities BEFORE SaveChanges, in the same transaction.
// Handlers do in-process work and/or collect integration events into the IIntegrationEventStore (which
// the DbContext publishes after commit). Loops while handlers raise new events, capped at 5x (a runaway
// cascade is treated as a code smell). Handlers report failures via the shared Result railway; the first
// failing handler aborts the run and the failure flows back to the caller (the DbContext turns it into
// an AppException so it surfaces as a coded ProblemDetail).
public sealed class DomainEventRunner
{
    private const int MaxCascade = 5;
    private readonly IServiceProvider _serviceProvider;

    public DomainEventRunner(IServiceProvider serviceProvider) => _serviceProvider = serviceProvider;

    public async Task<Result> RunDomainEventHandlers(DbContext dbContext)
    {
        var loopCount = 0;
        bool ranAny;

        do
        {
            var pending = dbContext.ChangeTracker.Entries<EntityEventsBase>()
                .SelectMany(entry => entry.Entity.GetDomainEventsThenClear())
                .ToList();

            ranAny = pending.Count > 0;

            foreach (var domainEvent in pending)
            foreach (var handler in ResolveHandlers(domainEvent.GetType()))
            {
                var result = await handler.HandleAsync(domainEvent).ConfigureAwait(false);
                if (result.IsFailure)
                    return result;
            }

            if (++loopCount > MaxCascade)
                throw new InvalidOperationException(
                    $"Domain-event cascade exceeded {MaxCascade} iterations — likely a handler that keeps " +
                    "raising new events. Treated as a code smell.");
        }
        while (ranAny);

        return Result.Success();
    }

    private IEnumerable<HandlerWrapper> ResolveHandlers(Type eventType)
    {
        var handlerInterface = typeof(IDomainEventHandler<>).MakeGenericType(eventType);
        var wrapperType = typeof(HandlerWrapper<>).MakeGenericType(eventType);

        foreach (var handler in _serviceProvider.GetServices(handlerInterface))
        {
            if (handler is null) continue;
            yield return (HandlerWrapper)Activator.CreateInstance(wrapperType, handler)!;
        }
    }

    private abstract class HandlerWrapper
    {
        public abstract Task<Result> HandleAsync(IDomainEvent domainEvent);
    }

    private sealed class HandlerWrapper<T> : HandlerWrapper where T : IDomainEvent
    {
        private readonly IDomainEventHandler<T> _handler;
        public HandlerWrapper(IDomainEventHandler<T> handler) => _handler = handler;
        public override Task<Result> HandleAsync(IDomainEvent domainEvent) => _handler.HandleAsync((T)domainEvent);
    }
}
