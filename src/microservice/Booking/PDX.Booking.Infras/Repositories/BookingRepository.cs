using Microsoft.EntityFrameworkCore;
using PDX.Core.Ddd;

namespace PDX.Booking;

// Inherits generic CRUD from GenericRepository<Booking>; overrides GetById to Include items and adds
// the idempotency-key lookup. Returns TRACKED aggregates so handlers can mutate them.
public sealed class BookingRepository : GenericRepository<Booking>, IBookingRepository
{
    public BookingRepository(BookingDbContext dbContext) : base(dbContext) { }

    public override Task<Booking?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
        => Query().Include(b => b.Items).FirstOrDefaultAsync(b => b.Id == id, cancellationToken);

    public Task<Booking?> GetByIdempotencyKeyAsync(string idempotencyKey, CancellationToken cancellationToken = default)
        => Query().Include(b => b.Items).FirstOrDefaultAsync(b => b.IdempotencyKey == idempotencyKey, cancellationToken);
}
