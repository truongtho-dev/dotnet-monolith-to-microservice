using Microsoft.Extensions.Logging;
using PDX.Core.Contracts;
using PDX.Core.Messaging;

namespace PDX.Booking;

// Saga reaction: payment captured -> the booking moves Pending -> Confirmed (guarded/idempotent).
public sealed class PaymentCapturedIntegrationEventHandler : IntegrationEventHandler<PaymentCapturedIntegrationEvent>
{
    private readonly IBookingRepository _repository;
    private readonly ILogger<PaymentCapturedIntegrationEventHandler> _logger;

    public PaymentCapturedIntegrationEventHandler(IBookingRepository repository, ILogger<PaymentCapturedIntegrationEventHandler> logger)
    {
        _repository = repository;
        _logger = logger;
    }

    protected override async Task HandleAsync(PaymentCapturedIntegrationEvent message, CancellationToken cancellationToken = default)
    {
        var booking = await _repository.GetByIdAsync(message.BookingId, cancellationToken);
        if (booking is null) { _logger.LogWarning("PaymentCaptured for unknown booking {BookingId}", message.BookingId); return; }
        booking.MarkConfirmed(message.PaymentRef);
    }
}
