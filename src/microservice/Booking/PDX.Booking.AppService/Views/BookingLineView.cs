namespace PDX.Booking;

public sealed record BookingLineView(Guid InventoryItemId, int Quantity, decimal UnitPrice);
