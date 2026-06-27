namespace PDX.Api.Modules.Booking;

public sealed record CreateBookingRequest(Guid CustomerId, List<BookingLine> Items);

public sealed record BookingLine(Guid InventoryItemId, int Quantity);

public sealed record BookingView(
    Guid Id,
    Guid CustomerId,
    string Status,
    decimal TotalAmount,
    List<BookingItemView> Items);

public sealed record BookingItemView(Guid InventoryItemId, int Quantity, decimal UnitPrice);
