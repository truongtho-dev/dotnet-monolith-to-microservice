using System.Net;
using System.Net.Http.Json;
using PDX.Api.Modules.Booking;
using PDX.Api.Modules.Inventory;
using Xunit;

namespace PDX.Api.IntegrationTests.Scenarios.Booking;

[Collection(nameof(IntegrationCollection))]
public class BookingTest : IAsyncLifetime
{
    private static readonly Guid HotelRoom = Guid.Parse("11111111-1111-1111-1111-111111111111");  // qty 10, price 1500
    private static readonly Guid FlightSeat = Guid.Parse("22222222-2222-2222-2222-222222222222"); // qty 5,  price 800

    private readonly PdxTestFactory _factory;
    private readonly HttpClient _client;

    public BookingTest(PdxTestFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    public Task InitializeAsync() => _factory.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    private static CreateBookingRequest Request(Guid itemId, int qty) =>
        new(Guid.NewGuid(), new List<BookingLine> { new(itemId, qty) });

    private async Task<int> ReservedAsync(Guid itemId)
    {
        var items = await _client.GetFromJsonAsync<List<InventoryItemView>>("/api/inventory");
        return items!.Single(i => i.Id == itemId).ReservedQuantity;
    }

    [Fact]
    public async Task CreateBooking_HappyPath_ConfirmsAndReservesInventory()
    {
        var response = await _client.PostAsJsonAsync("/api/bookings", Request(HotelRoom, 2));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var view = await response.Content.ReadFromJsonAsync<BookingView>();
        Assert.Equal("Confirmed", view!.Status);
        Assert.Equal(3000m, view.TotalAmount);
        Assert.Equal(2, await ReservedAsync(HotelRoom));
    }

    [Fact]
    public async Task CreateBooking_WhenPaymentDeclined_RollsBackInventory()
    {
        // Hotel x7 = 10,500 > 10,000 per-charge limit -> declined.
        var response = await _client.PostAsJsonAsync("/api/bookings", Request(HotelRoom, 7));

        Assert.Equal(HttpStatusCode.PaymentRequired, response.StatusCode);
        Assert.Equal(0, await ReservedAsync(HotelRoom)); // reservation rolled back
    }

    [Fact]
    public async Task CreateBooking_WhenInsufficientInventory_RollsBack()
    {
        var response = await _client.PostAsJsonAsync("/api/bookings", Request(FlightSeat, 6)); // only 5 available

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(0, await ReservedAsync(FlightSeat));
    }

    [Fact]
    public async Task GetBooking_ReturnsBooking_AndUnknownIs404()
    {
        var created = await _client.PostAsJsonAsync("/api/bookings", Request(HotelRoom, 1));
        var view = await created.Content.ReadFromJsonAsync<BookingView>();

        var get = await _client.GetAsync($"/api/bookings/{view!.Id}");
        Assert.Equal(HttpStatusCode.OK, get.StatusCode);
        var fetched = await get.Content.ReadFromJsonAsync<BookingView>();
        Assert.Equal(view.Id, fetched!.Id);
        Assert.Single(fetched.Items);

        var missing = await _client.GetAsync($"/api/bookings/{Guid.NewGuid()}");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task CancelBooking_ReleasesInventoryAndCancels()
    {
        var created = await _client.PostAsJsonAsync("/api/bookings", Request(HotelRoom, 2));
        var view = await created.Content.ReadFromJsonAsync<BookingView>();
        Assert.Equal(2, await ReservedAsync(HotelRoom));

        var cancel = await _client.PostAsync($"/api/bookings/{view!.Id}/cancel", null);

        Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);
        var cancelled = await cancel.Content.ReadFromJsonAsync<BookingView>();
        Assert.Equal("Cancelled", cancelled!.Status);
        Assert.Equal(0, await ReservedAsync(HotelRoom)); // released
    }

    [Fact]
    public async Task CancelBooking_WhenAlreadyCancelled_Returns409()
    {
        var created = await _client.PostAsJsonAsync("/api/bookings", Request(HotelRoom, 1));
        var view = await created.Content.ReadFromJsonAsync<BookingView>();
        await _client.PostAsync($"/api/bookings/{view!.Id}/cancel", null);

        var second = await _client.PostAsync($"/api/bookings/{view.Id}/cancel", null);

        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
    }
}
