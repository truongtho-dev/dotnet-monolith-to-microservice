using System.Net;
using AutoMapper;
using PDX.Core.Contracts;
using PDX.Core.Messaging;
using PDX.Core.Results;

namespace PDX.Booking;

public sealed class BookingAppService : IBookingAppService
{
    private readonly IBookingRepository _repository;
    private readonly IServiceBusPublisher _publisher;
    private readonly IMapper _mapper;

    public BookingAppService(IBookingRepository repository, IServiceBusPublisher publisher, IMapper mapper)
    {
        _repository = repository;
        _publisher = publisher;
        _mapper = mapper;
    }

    public async Task<Result<BookingView>> CreateAsync(
        CreateBookingRequest request, string idempotencyKey, CancellationToken cancellationToken = default)
    {
        if (request.Items is null || request.Items.Count == 0)
            return Result<BookingView>.Failure(new Error(BookingErrorCodes.EmptyItems, "A booking must contain at least one item."));

        var existing = await _repository.GetByIdempotencyKeyAsync(idempotencyKey, cancellationToken);
        if (existing is not null)
            return Result<BookingView>.Success(_mapper.Map<BookingView>(existing));

        var booking = Booking.Create(
            request.CustomerId,
            request.Currency,
            idempotencyKey,
            request.Items.Select(i => (i.InventoryItemId, i.Quantity, i.UnitPrice)));

        await _repository.AddAsync(booking, cancellationToken);
        await _repository.SaveChangesAsync(cancellationToken); // commit Pending -> after-save handler publishes BookingCreated

        return Result<BookingView>.Success(_mapper.Map<BookingView>(booking));
    }

    public async Task<Result<BookingView>> GetAsync(Guid bookingId, CancellationToken cancellationToken = default)
    {
        var booking = await _repository.GetByIdAsync(bookingId, cancellationToken);
        return booking is null
            ? Result<BookingView>.Failure(new Error(BookingErrorCodes.NotFound, $"Booking '{bookingId}' was not found.", HttpStatusCode.NotFound))
            : Result<BookingView>.Success(_mapper.Map<BookingView>(booking));
    }

    public async Task<Result<BookingView>> CancelAsync(Guid bookingId, CancellationToken cancellationToken = default)
    {
        var booking = await _repository.GetByIdAsync(bookingId, cancellationToken);
        if (booking is null)
            return Result<BookingView>.Failure(new Error(BookingErrorCodes.NotFound, $"Booking '{bookingId}' was not found.", HttpStatusCode.NotFound));

        if (!booking.CanCancel)
            return Result<BookingView>.Failure(new Error(BookingErrorCodes.NotCancellable, $"Booking is not cancellable (status = {booking.Status}).", HttpStatusCode.Conflict));

        booking.Cancel(); // -> BookingCancelledDomainEvent -> publish BookingCancelled -> refund saga
        await _repository.SaveChangesAsync(cancellationToken);

        return Result<BookingView>.Success(_mapper.Map<BookingView>(booking));
    }

    public async Task<Result<BookingView>> ReplayAsync(Guid bookingId, CancellationToken cancellationToken = default)
    {
        var booking = await _repository.GetByIdAsync(bookingId, cancellationToken);
        if (booking is null)
            return Result<BookingView>.Failure(new Error(BookingErrorCodes.NotFound, $"Booking '{bookingId}' was not found.", HttpStatusCode.NotFound));

        await _publisher.PublishAsync(new BookingCreatedIntegrationEvent
        {
            BookingId = booking.Id,
            CustomerId = booking.CustomerId,
            Amount = booking.TotalAmount,
            Currency = booking.Currency,
            IdempotencyKey = booking.IdempotencyKey,
        }, cancellationToken);

        return Result<BookingView>.Success(_mapper.Map<BookingView>(booking));
    }
}
