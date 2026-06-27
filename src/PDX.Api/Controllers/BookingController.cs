using Microsoft.AspNetCore.Mvc;
using PDX.Api.Modules.Booking;

namespace PDX.Api.Controllers;

[ApiController]
[Route("api/bookings")]
public sealed class BookingController : ControllerBase
{
    private readonly IBookingService _bookings;

    public BookingController(IBookingService bookings) => _bookings = bookings;

    /// <summary>F-B1 · CreateBooking — reserves inventory + charges payment in one ACID transaction.</summary>
    [HttpPost]
    public async Task<ActionResult<BookingView>> Create([FromBody] CreateBookingRequest request, CancellationToken ct)
    {
        var view = await _bookings.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { id = view.Id }, view);
    }

    /// <summary>F-B2 · GetBooking.</summary>
    [HttpGet("{id:guid}")]
    public async Task<ActionResult<BookingView>> Get(Guid id, CancellationToken ct)
        => Ok(await _bookings.GetAsync(id, ct));

    /// <summary>F-B3 · CancelBooking — releases inventory + refunds payment in one ACID transaction.</summary>
    [HttpPost("{id:guid}/cancel")]
    public async Task<ActionResult<BookingView>> Cancel(Guid id, CancellationToken ct)
        => Ok(await _bookings.CancelAsync(id, ct));
}
