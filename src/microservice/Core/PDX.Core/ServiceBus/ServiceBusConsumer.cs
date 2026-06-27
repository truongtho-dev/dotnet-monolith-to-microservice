using Azure.Messaging.ServiceBus;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PDX.Core.Messaging;

namespace PDX.Core.ServiceBus;

// Generic, DbContext-agnostic Service Bus consumer reused by every app (the Booking microservice and the
// legacy monolith adapter). Per message: resolve the integration-event handlers matching the event name,
// run them (they mutate their aggregate and/or collect outbound events into IIntegrationEventStore),
// then commit + publish-after-commit via IPublishingSaveChanges, and only then ack the message
// (ack-after-commit). A handler/commit failure means no ack -> Service Bus redelivers (at-least-once).
public sealed class ServiceBusConsumer : BackgroundService
{
    private readonly ServiceBusClient _client;
    private readonly ServiceBusOptions _options;
    private readonly ServiceBusInitializer _initializer;
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger<ServiceBusConsumer> _logger;
    private ServiceBusProcessor? _processor;

    public ServiceBusConsumer(
        ServiceBusClient client,
        IOptions<ServiceBusOptions> options,
        ServiceBusInitializer initializer,
        IServiceProvider serviceProvider,
        ILogger<ServiceBusConsumer> logger)
    {
        _client = client;
        _options = options.Value;
        _initializer = initializer;
        _serviceProvider = serviceProvider;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try { await _initializer.EnsureAsync(stoppingToken); }
        catch (Exception ex) { _logger.LogWarning(ex, "Service Bus topology init skipped (assuming pre-created)."); }

        _processor = _client.CreateProcessor(_options.SubscribeTopic, _options.SubscriptionName,
            new ServiceBusProcessorOptions { AutoCompleteMessages = false, MaxConcurrentCalls = 1 });

        _processor.ProcessMessageAsync += OnMessageAsync;
        _processor.ProcessErrorAsync += args =>
        {
            _logger.LogError(args.Exception, "Service Bus processing error on {Entity}", args.EntityPath);
            return Task.CompletedTask;
        };

        await _processor.StartProcessingAsync(stoppingToken);
    }

    private async Task OnMessageAsync(ProcessMessageEventArgs args)
    {
        var eventName = args.Message.ApplicationProperties.TryGetValue("eventName", out var v)
            ? v?.ToString() : args.Message.Subject;
        var body = args.Message.Body.ToString();

        using var scope = _serviceProvider.CreateScope();
        var sp = scope.ServiceProvider;

        var handlers = sp.GetServices<IIntegrationEventHandler>()
            .Where(h => string.Equals(h.EventName, eventName, StringComparison.OrdinalIgnoreCase));
        foreach (var handler in handlers)
            await handler.HandleAsync(body, args.CancellationToken);

        // Commit the handlers' work AND publish any integration events they collected (publish-after-commit).
        var saveChanges = sp.GetRequiredService<IPublishingSaveChanges>();
        await saveChanges.SaveChangesAsync(args.CancellationToken);

        await args.CompleteMessageAsync(args.Message); // ack only after commit
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        if (_processor is not null)
        {
            await _processor.StopProcessingAsync(cancellationToken);
            await _processor.DisposeAsync();
        }
        await base.StopAsync(cancellationToken);
    }
}
