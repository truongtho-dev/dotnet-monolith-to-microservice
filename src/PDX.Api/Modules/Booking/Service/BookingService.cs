using AutoMapper;
using PDX.Api.Common;
using PDX.Api.Data;
using PDX.Api.Modules.Inventory;
using PDX.Api.Modules.Payment;
using Microsoft.EntityFrameworkCore;

namespace PDX.Api.Modules.Booking;

/// <summary>
/// The orchestrator. It calls Inventory and Payment IN-PROCESS and commits everything with a
/// SINGLE SaveChanges — one ACID transaction spanning all three modules. If any step throws,
/// nothing is persisted (full rollback). This is the legacy coupling the microservice will replace
/// with a saga + eventual consistency.
/// </summary>
public sealed class BookingService : IBookingService
{
    private readonly PdxDbContext _db;
    private readonly IInventoryService _inventory;
    private readonly IPaymentService _payment;
    private readonly IMapper _mapper;

    public BookingService(PdxDbContext db, IInventoryService inventory, IPaymentService payment, IMapper mapper)
    {
        _db = db;
        _inventory = inventory;
        _payment = payment;
        _mapper = mapper;
    }

    // F-B1 · CreateBooking
    public async Task<BookingView> CreateAsync(CreateBookingRequest request, CancellationToken ct = default)
    {
        if (request.Items is null || request.Items.Count == 0)
            throw new ArgumentException("A booking must contain at least one item.", nameof(request));

        var booking = new Booking(request.CustomerId);

        // Reserve inventory (in-process) and build the booking lines — all within this transaction.
        foreach (var line in request.Items)
        {
            await _inventory.ReserveAsync(line.InventoryItemId, line.Quantity, ct);
            var unitPrice = await _inventory.GetUnitPriceAsync(line.InventoryItemId, ct);
            booking.AddItem(line.InventoryItemId, line.Quantity, unitPrice);
        }

        _db.Bookings.Add(booking);

        // Charge payment (in-process). A decline throws -> the whole transaction rolls back.
        await _payment.ChargeAsync(booking.Id, request.CustomerId, booking.TotalAmount, ct);

        // ONE commit for booking + items + inventory reservation + payment.
        await _db.SaveChangesAsync(ct);

        return _mapper.Map<BookingView>(booking);
    }

    // F-B2 · GetBooking
    public async Task<BookingView> GetAsync(Guid bookingId, CancellationToken ct = default)
    {
        var booking = await _db.Bookings.AsNoTracking()
            .Include(b => b.Items)
            .FirstOrDefaultAsync(b => b.Id == bookingId, ct)
            ?? throw new NotFoundException("Booking", bookingId);
        return _mapper.Map<BookingView>(booking);
    }

    // F-B3 · CancelBooking
    public async Task<BookingView> CancelAsync(Guid bookingId, CancellationToken ct = default)
    {
        var booking = await _db.Bookings
            .Include(b => b.Items)
            .FirstOrDefaultAsync(b => b.Id == bookingId, ct)
            ?? throw new NotFoundException("Booking", bookingId);

        // Validate state first (throws InvalidBookingStateException -> 409) before any side effects.
        booking.Cancel();

        foreach (var item in booking.Items)
            await _inventory.ReleaseAsync(item.InventoryItemId, item.Quantity, ct);

        await _payment.RefundAsync(booking.Id, ct);

        await _db.SaveChangesAsync(ct); // single transaction
        return _mapper.Map<BookingView>(booking);
    }
}
