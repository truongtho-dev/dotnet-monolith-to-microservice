namespace PDX.Booking;

public sealed record BookingView(
    Guid Id,
    Guid CustomerId,
    string Status,
    decimal TotalAmount,
    string Currency,
    List<BookingLineView> Items);
