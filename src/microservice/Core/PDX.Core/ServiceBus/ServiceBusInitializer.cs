using Azure.Messaging.ServiceBus.Administration;
using Microsoft.Extensions.Options;

namespace PDX.Core.ServiceBus;

// Ensures the topics this app uses exist and that its subscription (on the topic it consumes) filters to
// exactly the event types it wants (by the "eventName" application property). Topic-per-producer: this
// app owns PublishTopic and listens on SubscribeTopic. Both topics are ensured (idempotent) so startup
// order between the two services doesn't matter; the subscription + rule live on SubscribeTopic.
public sealed class ServiceBusInitializer
{
    private readonly ServiceBusAdministrationClient _admin;
    private readonly ServiceBusOptions _options;

    public ServiceBusInitializer(ServiceBusAdministrationClient admin, IOptions<ServiceBusOptions> options)
    {
        _admin = admin;
        _options = options.Value;
    }

    public async Task EnsureAsync(CancellationToken cancellationToken = default)
    {
        // Ensure both topics exist (this app's own publish topic, and the other service's topic it consumes).
        await EnsureTopicAsync(_options.PublishTopic, cancellationToken);
        await EnsureTopicAsync(_options.SubscribeTopic, cancellationToken);

        // This app's subscription lives on the topic it consumes from.
        if (!await _admin.SubscriptionExistsAsync(_options.SubscribeTopic, _options.SubscriptionName, cancellationToken))
            await _admin.CreateSubscriptionAsync(
                new CreateSubscriptionOptions(_options.SubscribeTopic, _options.SubscriptionName), cancellationToken);

        var filter = _options.SubscribedEvents.Length > 0
            ? string.Join(" OR ", _options.SubscribedEvents.Select(e => $"eventName = '{e}'"))
            : "1=1";

        // Replace whatever rules exist with a single filter for this subscription's events.
        await foreach (var rule in _admin.GetRulesAsync(_options.SubscribeTopic, _options.SubscriptionName, cancellationToken))
            await _admin.DeleteRuleAsync(_options.SubscribeTopic, _options.SubscriptionName, rule.Name, cancellationToken);

        await _admin.CreateRuleAsync(
            _options.SubscribeTopic, _options.SubscriptionName,
            new CreateRuleOptions("EventFilter", new SqlRuleFilter(filter)), cancellationToken);
    }

    private async Task EnsureTopicAsync(string topic, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(topic) && !await _admin.TopicExistsAsync(topic, cancellationToken))
            await _admin.CreateTopicAsync(topic, cancellationToken);
    }
}
