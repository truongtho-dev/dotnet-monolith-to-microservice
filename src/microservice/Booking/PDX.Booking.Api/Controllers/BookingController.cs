using Microsoft.AspNetCore.Mvc;

namespace PDX.Booking;

[ApiController]
[Route("api/v1/bookings")]
public sealed class BookingController : ControllerBase
{
    private readonly IBookingAppService _bookings;

    public BookingController(IBookingAppService bookings) => _bookings = bookings;

    [HttpPost]
    public async Task<ActionResult<BookingView>> Create(
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
        [FromBody] CreateBookingRequest request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey))
            idempotencyKey = Guid.NewGuid().ToString();

        var result = await _bookings.CreateAsync(request, idempotencyKey, cancellationToken);
        return result.Send();
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<BookingView>> Get(Guid id, CancellationToken cancellationToken)
        => (await _bookings.GetAsync(id, cancellationToken)).Send();

    [HttpPost("{id:guid}/cancel")]
    public async Task<ActionResult<BookingView>> Cancel(Guid id, CancellationToken cancellationToken)
        => (await _bookings.CancelAsync(id, cancellationToken)).Send();

    [HttpPost("{id:guid}/replay")]
    public async Task<ActionResult<BookingView>> Replay(Guid id, CancellationToken cancellationToken)
        => (await _bookings.ReplayAsync(id, cancellationToken)).Send();
}
