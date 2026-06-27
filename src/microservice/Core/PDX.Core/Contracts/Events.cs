namespace PDX.Core.Contracts;

// The 5 integration events on the Booking <-> Payment seam. Booking (new service) emits
// BookingCreated/BookingCancelled; the monolith's Payment emits the payment results. The
// "IntegrationEvent" suffix distinguishes the wire contract from in-process domain events.

public sealed record BookingCreatedIntegrationEvent : IntegrationEvent
{
    public required Guid BookingId { get; init; }
    public required Guid CustomerId { get; init; }
    public required decimal Amount { get; init; }
    public required string Currency { get; init; }
    public required string IdempotencyKey { get; init; }
}

public sealed record BookingCancelledIntegrationEvent : IntegrationEvent
{
    public required Guid BookingId { get; init; }
    public string? PaymentRef { get; init; }
    public required decimal RefundAmount { get; init; }
}

public sealed record PaymentCapturedIntegrationEvent : IntegrationEvent
{
    public required Guid BookingId { get; init; }
    public required string PaymentRef { get; init; }
    public required decimal Amount { get; init; }
}

public sealed record PaymentFailedIntegrationEvent : IntegrationEvent
{
    public required Guid BookingId { get; init; }
    public required string Reason { get; init; }
}

public sealed record RefundCompletedIntegrationEvent : IntegrationEvent
{
    public required Guid BookingId { get; init; }
    public required string RefundRef { get; init; }
}
