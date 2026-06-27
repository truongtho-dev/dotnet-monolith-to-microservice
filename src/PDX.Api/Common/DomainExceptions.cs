namespace PDX.Api.Common;

/// <summary>
/// Base type for expected domain errors. The legacy app uses exceptions (not a Result type);
/// throwing one inside the booking flow aborts the single ACID transaction (full rollback).
/// </summary>
public abstract class DomainException : Exception
{
    protected DomainException(string message) : base(message) { }
}

public sealed class NotFoundException : DomainException
{
    public NotFoundException(string what, object id)
        : base($"{what} '{id}' was not found.") { }
}

public sealed class InsufficientInventoryException : DomainException
{
    public InsufficientInventoryException(Guid itemId, int requested, int available)
        : base($"Inventory item '{itemId}' has insufficient stock: requested {requested}, available {available}.") { }
}

public sealed class PaymentDeclinedException : DomainException
{
    public PaymentDeclinedException(decimal amount, string reason)
        : base($"Payment of {amount} was declined: {reason}.") { }
}

public sealed class InvalidBookingStateException : DomainException
{
    public InvalidBookingStateException(string message) : base(message) { }
}
