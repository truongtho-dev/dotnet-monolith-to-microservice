namespace PDX.Api.Modules.Payment;

public enum PaymentStatus
{
    Captured,
    Refunded
}

/// <summary>
/// Payment record for a booking. In the legacy world there is no real PSP: a charge is just a
/// row written inside the booking's transaction (so it commits/rolls back atomically with it).
/// </summary>
public class Payment
{
    public Guid Id { get; private set; }
    public Guid BookingId { get; private set; }
    public Guid CustomerId { get; private set; }
    public decimal Amount { get; private set; }
    public PaymentStatus Status { get; private set; }

    private Payment() { }

    public Payment(Guid bookingId, Guid customerId, decimal amount)
    {
        Id = Guid.NewGuid();
        BookingId = bookingId;
        CustomerId = customerId;
        Amount = amount;
        Status = PaymentStatus.Captured;
    }

    public void Refund() => Status = PaymentStatus.Refunded;
}
