namespace PDX.Booking;

public static class BookingErrorCodes
{
    public const string NotFound = "BOOKING_NOT_FOUND";
    public const string EmptyItems = "BOOKING_EMPTY_ITEMS";
    public const string NotCancellable = "BOOKING_NOT_CANCELLABLE";
    public const string IdempotencyKeyConflict = "IDEMPOTENCY_KEY_CONFLICT";
}
