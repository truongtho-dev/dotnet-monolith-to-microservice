using PDX.Core.Ddd;

namespace PDX.Booking;

public sealed class Booking : AggregateRoot
{
    private readonly List<BookingItem> _items = new();

    public Guid CustomerId { get; private set; }
    public BookingStatus Status { get; private set; }
    public decimal TotalAmount { get; private set; }
    public string Currency { get; private set; } = "USD";
    public string IdempotencyKey { get; private set; } = default!;
    public string? PaymentRef { get; private set; }
    public IReadOnlyCollection<BookingItem> Items => _items;

    private Booking() { } // EF

    private Booking(Guid customerId, string currency, string idempotencyKey)
    {
        CustomerId = customerId;
        Currency = currency;
        IdempotencyKey = idempotencyKey;
        Status = BookingStatus.Pending;
    }

    public static Booking Create(
        Guid customerId,
        string currency,
        string idempotencyKey,
        IEnumerable<(Guid InventoryItemId, int Quantity, decimal UnitPrice)> lines)
    {
        var booking = new Booking(customerId, currency, idempotencyKey);
        foreach (var line in lines)
            booking.AddItem(line.InventoryItemId, line.Quantity, line.UnitPrice);

        if (booking._items.Count == 0)
            throw new ArgumentException("A booking must contain at least one item.");

        booking.AddEvent(new BookingCreatedEvent(booking.Id, customerId, booking.TotalAmount, currency, idempotencyKey));
        return booking;
    }

    private void AddItem(Guid inventoryItemId, int quantity, decimal unitPrice)
    {
        _items.Add(new BookingItem(Id, inventoryItemId, quantity, unitPrice));
        TotalAmount += quantity * unitPrice;
    }

    // Inbound: payment succeeded. Guarded — only meaningful while Pending.
    public void MarkConfirmed(string paymentRef)
    {
        if (Status != BookingStatus.Pending) return; // stale/duplicate -> ignore
        Status = BookingStatus.Confirmed;
        PaymentRef = paymentRef;
    }

    // Inbound: payment failed/timed out. Guarded.
    public void MarkFailed()
    {
        if (Status != BookingStatus.Pending) return;
        Status = BookingStatus.Failed;
    }

    public bool CanCancel => Status == BookingStatus.Confirmed;

    public void Cancel()
    {
        if (!CanCancel)
            throw new InvalidOperationException($"Booking '{Id}' is not cancellable (status = {Status}).");
        Status = BookingStatus.Cancelled;
        AddEvent(new BookingCancelledEvent(Id, PaymentRef, TotalAmount));
    }

    // Inbound: refund settled. Guarded.
    public void MarkRefunded()
    {
        if (Status != BookingStatus.Cancelled) return;
        Status = BookingStatus.Refunded;
    }
}
