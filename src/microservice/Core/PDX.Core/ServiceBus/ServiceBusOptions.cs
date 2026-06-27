namespace PDX.Core.ServiceBus;

// Per-application Service Bus configuration (bound from the "ServiceBus" config section). Topic-per-
// producer topology: each service OWNS and publishes to its PublishTopic, and consumes the other
// service's events from SubscribeTopic via its own SubscriptionName (+ the event types it filters for).
public sealed class ServiceBusOptions
{
    public const string SectionName = "ServiceBus";

    public string ConnectionString { get; set; } = string.Empty;

    // The topic this app publishes its own integration events to (it owns it).
    public string PublishTopic { get; set; } = string.Empty;

    // The topic this app consumes from (owned by the other service), via SubscriptionName below.
    public string SubscribeTopic { get; set; } = string.Empty;

    public string SubscriptionName { get; set; } = string.Empty;
    public string[] SubscribedEvents { get; set; } = Array.Empty<string>();
}
