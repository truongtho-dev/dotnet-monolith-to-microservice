using Microsoft.Extensions.Logging;
using PDX.Api.Data;
using PDX.Core.Messaging;
using PDX.Core.ServiceBus;

namespace PDX.Api.Modules.Payment.MessagingAdapter;

// [MS-EXTRACTION] The monolith's consume-side commit+publish seam. The legacy PdxDbContext is NOT
// overridden; this thin adapter mirrors the microservice's publish-after-commit: commit the Payment row,
// then publish the integration events the handler collected. Lets the shared ServiceBusConsumer stay
// DbContext-agnostic (it just resolves IPublishingSaveChanges).
public sealed class PaymentEventPublishingSaveChanges : IPublishingSaveChanges
{
    private readonly PdxDbContext _db;
    private readonly IIntegrationEventStore _store;
    private readonly IServiceBusPublisher _publisher;
    private readonly ILogger<PaymentEventPublishingSaveChanges> _logger;

    public PaymentEventPublishingSaveChanges(
        PdxDbContext db,
        IIntegrationEventStore store,
        IServiceBusPublisher publisher,
        ILogger<PaymentEventPublishingSaveChanges> logger)
    {
        _db = db;
        _store = store;
        _publisher = publisher;
        _logger = logger;
    }

    public async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        var result = await _db.SaveChangesAsync(cancellationToken);
        // Publish unconditionally (even when nothing was persisted, e.g. a decline emits PaymentFailed
        // without a row). A publish failure after commit stalls the saga until replay — by design.
        await _store.PublishCollectedAsync(_publisher, _logger, cancellationToken);
        return result;
    }
}
