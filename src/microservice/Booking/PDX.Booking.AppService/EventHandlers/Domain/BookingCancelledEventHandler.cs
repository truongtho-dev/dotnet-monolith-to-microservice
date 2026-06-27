using PDX.Core.Contracts;
using PDX.Core.Ddd;
using PDX.Core.Messaging;
using PDX.Core.Results;

namespace PDX.Booking;

// Translates the BookingCancelledEvent domain event into an integration event and collects it in the
// store; the DbContext publishes the store to the bus after commit.
public sealed class BookingCancelledEventHandler : IDomainEventHandler<BookingCancelledEvent>
{
    private readonly IIntegrationEventStore _integrationEventStore;

    public BookingCancelledEventHandler(IIntegrationEventStore integrationEventStore)
        => _integrationEventStore = integrationEventStore;

    public Task<Result> HandleAsync(BookingCancelledEvent e)
    {
        _integrationEventStore.AddEvent(new BookingCancelledIntegrationEvent
        {
            BookingId = e.BookingId,
            PaymentRef = e.PaymentRef,
            RefundAmount = e.RefundAmount,
        });
        return Task.FromResult(Result.Success());
    }
}
