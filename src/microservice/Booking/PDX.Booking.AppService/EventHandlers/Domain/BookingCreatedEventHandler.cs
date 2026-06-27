using PDX.Core.Contracts;
using PDX.Core.Ddd;
using PDX.Core.Messaging;
using PDX.Core.Results;

namespace PDX.Booking;

// Translates the BookingCreatedEvent domain event into an integration event and collects it in the
// store; the DbContext publishes the store to the bus after commit.
public sealed class BookingCreatedEventHandler : IDomainEventHandler<BookingCreatedEvent>
{
    private readonly IIntegrationEventStore _integrationEventStore;

    public BookingCreatedEventHandler(IIntegrationEventStore integrationEventStore)
        => _integrationEventStore = integrationEventStore;

    public Task<Result> HandleAsync(BookingCreatedEvent e)
    {
        _integrationEventStore.AddEvent(new BookingCreatedIntegrationEvent
        {
            BookingId = e.BookingId,
            CustomerId = e.CustomerId,
            Amount = e.Amount,
            Currency = e.Currency,
            IdempotencyKey = e.IdempotencyKey,
        });
        return Task.FromResult(Result.Success());
    }
}
