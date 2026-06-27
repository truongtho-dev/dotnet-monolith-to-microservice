using PDX.Core.Ddd;

namespace PDX.Booking;

public sealed class BookingItem : EntityBase
{
    public Guid BookingId { get; private set; }
    public Guid InventoryItemId { get; private set; }
    public int Quantity { get; private set; }
    public decimal UnitPrice { get; private set; }

    private BookingItem() { } // EF

    public BookingItem(Guid bookingId, Guid inventoryItemId, int quantity, decimal unitPrice)
    {
        BookingId = bookingId;
        InventoryItemId = inventoryItemId;
        Quantity = quantity;
        UnitPrice = unitPrice;
    }
}
