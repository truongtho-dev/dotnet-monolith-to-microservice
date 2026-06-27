using PDX.Api.Common;
using PDX.Api.Modules.Booking;
using Xunit;

namespace PDX.Api.UnitTests;

public class BookingTests
{
    [Fact]
    public void NewBooking_StartsConfirmed()
    {
        var booking = new Booking(Guid.NewGuid());

        Assert.Equal(BookingStatus.Confirmed, booking.Status);
        Assert.Equal(0m, booking.TotalAmount);
    }

    [Fact]
    public void AddItem_AccumulatesTotalAmount()
    {
        var booking = new Booking(Guid.NewGuid());

        booking.AddItem(Guid.NewGuid(), quantity: 2, unitPrice: 150m);
        booking.AddItem(Guid.NewGuid(), quantity: 1, unitPrice: 200m);

        Assert.Equal(500m, booking.TotalAmount);
        Assert.Equal(2, booking.Items.Count);
    }

    [Fact]
    public void Cancel_FromConfirmed_SetsCancelled()
    {
        var booking = new Booking(Guid.NewGuid());

        booking.Cancel();

        Assert.Equal(BookingStatus.Cancelled, booking.Status);
    }

    [Fact]
    public void Cancel_WhenAlreadyCancelled_ThrowsInvalidState()
    {
        var booking = new Booking(Guid.NewGuid());
        booking.Cancel();

        Assert.Throws<InvalidBookingStateException>(() => booking.Cancel());
    }
}
