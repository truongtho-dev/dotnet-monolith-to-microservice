namespace PDX.Api.Modules.Payment;

/// <summary>
/// In-process payment operations, called by Booking within the same transaction.
/// Charge/Refund mutate tracked state but do NOT SaveChanges — the Booking transaction commits.
/// </summary>
public interface IPaymentService
{
    // F-P1 — may throw PaymentDeclinedException (rolls back the whole booking)
    Task<Payment> ChargeAsync(Guid bookingId, Guid customerId, decimal amount, CancellationToken ct = default);

    // F-P2
    Task RefundAsync(Guid bookingId, CancellationToken ct = default);

    // [MS-EXTRACTION] Lets the eventing adapter make charge handling idempotent: a redelivered
    // BookingCreated must not produce a second charge.
    Task<Payment?> FindByBookingAsync(Guid bookingId, CancellationToken ct = default);
}
