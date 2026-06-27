using Microsoft.Extensions.Logging;
using PDX.Core.Contracts;
using PDX.Core.Messaging;

namespace PDX.Booking;

// Saga reaction: refund settled -> the booking moves Cancelled -> Refunded (guarded/idempotent).
public sealed class RefundCompletedIntegrationEventHandler : IntegrationEventHandler<RefundCompletedIntegrationEvent>
{
    private readonly IBookingRepository _repository;
    private readonly ILogger<RefundCompletedIntegrationEventHandler> _logger;

    public RefundCompletedIntegrationEventHandler(IBookingRepository repository, ILogger<RefundCompletedIntegrationEventHandler> logger)
    {
        _repository = repository;
        _logger = logger;
    }

    protected override async Task HandleAsync(RefundCompletedIntegrationEvent message, CancellationToken cancellationToken = default)
    {
        var booking = await _repository.GetByIdAsync(message.BookingId, cancellationToken);
        if (booking is null) { _logger.LogWarning("RefundCompleted for unknown booking {BookingId}", message.BookingId); return; }
        booking.MarkRefunded();
    }
}
