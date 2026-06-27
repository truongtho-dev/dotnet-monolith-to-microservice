using PDX.Core.Ddd;

namespace PDX.Booking;

// Booking-specific repository: generic CRUD from IRepository<Booking> + the idempotency-key lookup
// that backs duplicate-submit dedup (EC2).
public interface IBookingRepository : IRepository<Booking>
{
    Task<Booking?> GetByIdempotencyKeyAsync(string idempotencyKey, CancellationToken cancellationToken = default);
}
