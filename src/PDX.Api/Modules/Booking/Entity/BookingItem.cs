namespace PDX.Api.Modules.Booking;

public class BookingItem
{
    public Guid Id { get; private set; }
    public Guid BookingId { get; private set; }
    public Guid InventoryItemId { get; private set; }
    public int Quantity { get; private set; }
    public decimal UnitPrice { get; private set; }

    private BookingItem() { }

    public BookingItem(Guid bookingId, Guid inventoryItemId, int quantity, decimal unitPrice)
    {
        Id = Guid.NewGuid();
        BookingId = bookingId;
        InventoryItemId = inventoryItemId;
        Quantity = quantity;
        UnitPrice = unitPrice;
    }
}
