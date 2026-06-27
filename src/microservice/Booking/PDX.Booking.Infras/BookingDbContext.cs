using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using PDX.Core.Ddd;
using PDX.Core.Errors;
using PDX.Core.Messaging;
using PDX.Core.Results;
using PDX.Core.ServiceBus;

namespace PDX.Booking;

// The Booking service's OWN DbContext. Phase 1: it REUSES the SHARED legacy tables dbo.Bookings /
// dbo.BookingItems (mapped, ExcludeFromMigrations — the monolith owns their schema; extra columns were
// added there additively). No Booking-owned tables in Phase 1.
//
// SaveChanges follows the team's pattern: dispatch domain events BEFORE save (in the transaction); they
// collect integration events into the IIntegrationEventStore; AFTER commit, flush the store to the bus
// (publish-after-commit). A publish failure is logged, not rethrown — the state is committed and the
// rare lost event is recovered via the replay endpoint.
public sealed class BookingDbContext : DbContext, IPublishingSaveChanges
{
    private readonly DomainEventRunner _domainEventRunner;
    private readonly IIntegrationEventStore _integrationEventStore;
    private readonly IServiceBusPublisher _serviceBusPublisher;
    private readonly ILogger<BookingDbContext> _logger;

    public BookingDbContext(
        DbContextOptions<BookingDbContext> options,
        DomainEventRunner domainEventRunner,
        IIntegrationEventStore integrationEventStore,
        IServiceBusPublisher serviceBusPublisher,
        ILogger<BookingDbContext> logger) : base(options)
    {
        _domainEventRunner = domainEventRunner;
        _integrationEventStore = integrationEventStore;
        _serviceBusPublisher = serviceBusPublisher;
        _logger = logger;
    }

    public DbSet<Booking> Bookings => Set<Booking>();
    public DbSet<BookingItem> BookingItems => Set<BookingItem>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
        => modelBuilder.ApplyConfigurationsFromAssembly(typeof(BookingDbContext).Assembly);

    public override async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        // Dispatch domain events in-transaction; handlers collect integration events into the store.
        // A handler failure flows back on the shared Result railway; rethrow it as an AppException so it
        // surfaces as a coded ProblemDetail (not an opaque 500) via the GlobalExceptionHandler.
        var domainResult = await _domainEventRunner.RunDomainEventHandlers(this);
        if (domainResult.IsFailure)
        {
            var error = domainResult.Errors.Count > 0
                ? domainResult.Errors[0]
                : new Error("DOMAIN_EVENT_ERROR", "Domain event handling failed.");
            throw new AppException(error.Message, error.StatusCode, error.Code);
        }

        // Commit.
        var result = await base.SaveChangesAsync(cancellationToken);

        // Publish the collected integration events AFTER commit (shared publish-after-commit routine).
        await _integrationEventStore.PublishCollectedAsync(_serviceBusPublisher, _logger, cancellationToken);

        return result;
    }
}
