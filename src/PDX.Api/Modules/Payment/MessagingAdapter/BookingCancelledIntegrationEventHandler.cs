using PDX.Api.Common;
using PDX.Core.Contracts;
using PDX.Core.Messaging;

namespace PDX.Api.Modules.Payment.MessagingAdapter;

// [MS-EXTRACTION] F-P2: the monolith's Payment logic reacts to BookingCancelled — refund the captured
// payment, then emit RefundCompleted so the Booking service moves Cancelled -> Refunded.
public sealed class BookingCancelledIntegrationEventHandler : IntegrationEventHandler<BookingCancelledIntegrationEvent>
{
    private readonly IPaymentService _payment;
    private readonly IIntegrationEventStore _store;

    public BookingCancelledIntegrationEventHandler(IPaymentService payment, IIntegrationEventStore store)
    {
        _payment = payment;
        _store = store;
    }

    protected override async Task HandleAsync(BookingCancelledIntegrationEvent message, CancellationToken cancellationToken = default)
    {
        try
        {
            await _payment.RefundAsync(message.BookingId, cancellationToken);
        }
        catch (NotFoundException)
        {
            // No captured payment (already refunded, or a redelivered cancel) -> treat as already
            // compensated and still emit RefundCompleted; Booking's MarkRefunded is guarded/idempotent.
        }

        _store.AddEvent(new RefundCompletedIntegrationEvent
        {
            BookingId = message.BookingId,
            RefundRef = message.PaymentRef ?? message.BookingId.ToString(),
        });
    }
}
