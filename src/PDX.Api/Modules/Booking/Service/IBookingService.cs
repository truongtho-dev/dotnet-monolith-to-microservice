namespace PDX.Api.Modules.Booking;

public interface IBookingService
{
    Task<BookingView> CreateAsync(CreateBookingRequest request, CancellationToken ct = default);
    Task<BookingView> GetAsync(Guid bookingId, CancellationToken ct = default);
    Task<BookingView> CancelAsync(Guid bookingId, CancellationToken ct = default);
}
