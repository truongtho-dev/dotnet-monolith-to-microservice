using PDX.Core.Application;
using PDX.Core.Results;

namespace PDX.Booking;

public interface IBookingAppService : IAppService
{
    Task<Result<BookingView>> CreateAsync(CreateBookingRequest request, string idempotencyKey, CancellationToken cancellationToken = default);
    Task<Result<BookingView>> GetAsync(Guid bookingId, CancellationToken cancellationToken = default);
    Task<Result<BookingView>> CancelAsync(Guid bookingId, CancellationToken cancellationToken = default);
    Task<Result<BookingView>> ReplayAsync(Guid bookingId, CancellationToken cancellationToken = default);
}
