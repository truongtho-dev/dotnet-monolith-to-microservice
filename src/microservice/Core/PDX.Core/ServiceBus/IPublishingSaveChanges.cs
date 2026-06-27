namespace PDX.Core.ServiceBus;

// The consume-side commit seam: persist the work a message handler did, then publish the integration
// events it collected (publish-after-commit). This lets the generic ServiceBusConsumer stay agnostic of
// the concrete DbContext: the Booking service's own DbContext implements this directly (its
// SaveChangesAsync already runs domain events + publishes), while the legacy monolith provides a thin
// adapter over its shared DbContext. (Deliberately NOT named IUnitOfWork — persistence here is
// repository-as-unit-of-work; this seam is only about the consume-path commit+publish.)
public interface IPublishingSaveChanges
{
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
