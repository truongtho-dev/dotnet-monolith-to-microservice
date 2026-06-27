using PDX.Api.Common;
using PDX.Core.Contracts;
using PDX.Core.Messaging;

namespace PDX.Api.Modules.Payment.MessagingAdapter;

// [MS-EXTRACTION] F-P1: the monolith's Payment logic reacts to the Booking service's BookingCreated event
// over Service Bus — charge, then emit PaymentCaptured (success) or PaymentFailed (deterministic decline).
// The consumer commits the Payment row + publishes the emitted event (publish-after-commit) and acks.
public sealed class BookingCreatedIntegrationEventHandler : IntegrationEventHandler<BookingCreatedIntegrationEvent>
{
    private readonly IPaymentService _payment;
    private readonly IIntegrationEventStore _store;

    public BookingCreatedIntegrationEventHandler(IPaymentService payment, IIntegrationEventStore store)
    {
        _payment = payment;
        _store = store;
    }

    protected override async Task HandleAsync(BookingCreatedIntegrationEvent message, CancellationToken cancellationToken = default)
    {
        // Idempotency guard: a redelivered BookingCreated must not produce a second charge.
        var existing = await _payment.FindByBookingAsync(message.BookingId, cancellationToken);
        if (existing is not null)
        {
            // Re-emit the prior outcome so a duplicate still drives the booking to its terminal state
            // (Booking's transitions are guarded/idempotent).
            if (existing.Status == PaymentStatus.Captured)
                _store.AddEvent(new PaymentCapturedIntegrationEvent
                {
                    BookingId = message.BookingId,
                    PaymentRef = existing.Id.ToString(),
                    Amount = existing.Amount,
                });
            return;
        }

        try
        {
            var payment = await _payment.ChargeAsync(message.BookingId, message.CustomerId, message.Amount, cancellationToken);
            _store.AddEvent(new PaymentCapturedIntegrationEvent
            {
                BookingId = message.BookingId,
                PaymentRef = payment.Id.ToString(),
                Amount = payment.Amount,
            });
        }
        catch (PaymentDeclinedException ex)
        {
            // Deterministic business decline -> emit PaymentFailed and let the message ack (no retry).
            _store.AddEvent(new PaymentFailedIntegrationEvent { BookingId = message.BookingId, Reason = ex.Message });
        }
        catch (ArgumentException ex)
        {
            // Deterministic bad input (e.g. amount <= 0) -> same treatment.
            _store.AddEvent(new PaymentFailedIntegrationEvent { BookingId = message.BookingId, Reason = ex.Message });
        }
        // Any other (transient/infrastructure) exception bubbles -> message not acked -> Service Bus redelivers.
    }
}
