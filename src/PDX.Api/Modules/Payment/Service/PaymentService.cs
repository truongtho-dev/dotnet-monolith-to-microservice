using PDX.Api.Common;
using PDX.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace PDX.Api.Modules.Payment;

public sealed class PaymentService : IPaymentService
{
    private readonly PdxDbContext _db;

    /// <summary>Simulated authorization limit: a single charge above this is declined.</summary>
    private const decimal PerChargeLimit = 10_000m;

    public PaymentService(PdxDbContext db) => _db = db;

    public Task<Payment> ChargeAsync(Guid bookingId, Guid customerId, decimal amount, CancellationToken ct = default)
    {
        if (amount <= 0) throw new ArgumentException("Amount must be positive.", nameof(amount));
        if (amount > PerChargeLimit)
            throw new PaymentDeclinedException(amount, $"exceeds per-charge limit of {PerChargeLimit}");

        var payment = new Payment(bookingId, customerId, amount);
        _db.Payments.Add(payment); // committed by the Booking transaction
        return Task.FromResult(payment);
    }

    public async Task RefundAsync(Guid bookingId, CancellationToken ct = default)
    {
        var payment = await _db.Payments
            .FirstOrDefaultAsync(p => p.BookingId == bookingId && p.Status == PaymentStatus.Captured, ct)
            ?? throw new NotFoundException("Payment", bookingId);
        payment.Refund();
    }

    // [MS-EXTRACTION] Idempotency lookup for the eventing adapter (additive; legacy callers unaffected).
    public Task<Payment?> FindByBookingAsync(Guid bookingId, CancellationToken ct = default)
        => _db.Payments.FirstOrDefaultAsync(p => p.BookingId == bookingId, ct);
}
