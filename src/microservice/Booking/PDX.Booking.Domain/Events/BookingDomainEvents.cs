using PDX.Core.Ddd;

namespace PDX.Booking;

// In-process domain events raised by the aggregate (suffix "Event" distinguishes them from DTOs/other
// objects). An after-save handler translates each into an integration event and publishes it after commit.
public sealed record BookingCreatedEvent(
    Guid BookingId,
    Guid CustomerId,
    decimal Amount,
    string Currency,
    string IdempotencyKey) : IDomainEvent;

public sealed record BookingCancelledEvent(
    Guid BookingId,
    string? PaymentRef,
    decimal RefundAmount) : IDomainEvent;
