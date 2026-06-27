using Microsoft.Extensions.Logging;
using PDX.Core.Contracts;
using PDX.Core.Messaging;

namespace PDX.Booking;

// Saga reaction: payment failed/timed out -> the booking moves Pending -> Failed (guarded/idempotent).
// Compensation point: release any inventory hold (abstract participant, omitted in this scope).
public sealed class PaymentFailedIntegrationEventHandler : IntegrationEventHandler<PaymentFailedIntegrationEvent>
{
    private readonly IBookingRepository _repository;
    private readonly ILogger<PaymentFailedIntegrationEventHandler> _logger;

    public PaymentFailedIntegrationEventHandler(IBookingRepository repository, ILogger<PaymentFailedIntegrationEventHandler> logger)
    {
        _repository = repository;
        _logger = logger;
    }

    protected override async Task HandleAsync(PaymentFailedIntegrationEvent message, CancellationToken cancellationToken = default)
    {
        var booking = await _repository.GetByIdAsync(message.BookingId, cancellationToken);
        if (booking is null) { _logger.LogWarning("PaymentFailed for unknown booking {BookingId}", message.BookingId); return; }
        booking.MarkFailed();
    }
}
