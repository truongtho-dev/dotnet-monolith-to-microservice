using PDX.Api.Common;

namespace PDX.Api.Modules.Booking;

public enum BookingStatus
{
    Confirmed,
    Cancelled
}

/// <summary>
/// Booking aggregate (legacy). Created already-Confirmed because, in the monolith, inventory and
/// payment succeed synchronously inside the same ACID transaction before commit.
/// </summary>
public class Booking
{
    private readonly List<BookingItem> _items = new();

    public Guid Id { get; private set; }
    public Guid CustomerId { get; private set; }
    public BookingStatus Status { get; private set; }
    public decimal TotalAmount { get; private set; }
    public IReadOnlyCollection<BookingItem> Items => _items;

    // [MS-EXTRACTION] Additive (expand) columns for the extracted Booking service to reuse this shared
    // table. The monolith does NOT use them; they are nullable so legacy writes keep working untouched.
    public string? IdempotencyKey { get; private set; }
    public string? Currency { get; private set; }
    public string? PaymentRef { get; private set; }

    private Booking() { }

    public Booking(Guid customerId)
    {
        Id = Guid.NewGuid();
        CustomerId = customerId;
        Status = BookingStatus.Confirmed;
    }

    public void AddItem(Guid inventoryItemId, int quantity, decimal unitPrice)
    {
        _items.Add(new BookingItem(Id, inventoryItemId, quantity, unitPrice));
        TotalAmount += quantity * unitPrice;
    }

    public void Cancel()
    {
        if (Status != BookingStatus.Confirmed)
            throw new InvalidBookingStateException($"Booking '{Id}' is not cancellable (status = {Status}).");
        Status = BookingStatus.Cancelled;
    }
}
