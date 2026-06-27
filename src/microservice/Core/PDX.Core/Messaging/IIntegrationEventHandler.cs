using System.Text.Json;

namespace PDX.Core.Messaging;

public interface IIntegrationEventHandler
{
    string EventName { get; }
    Task HandleAsync(string message, CancellationToken cancellationToken = default);
}

public abstract class IntegrationEventHandler<T> : IIntegrationEventHandler where T : class
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    public string EventName => typeof(T).Name;

    public Task HandleAsync(string message, CancellationToken cancellationToken = default)
    {
        var model = JsonSerializer.Deserialize<T>(message, JsonOptions)
            ?? throw new InvalidOperationException($"Cannot deserialize message into {typeof(T).Name}.");
        return HandleAsync(model, cancellationToken);
    }

    protected abstract Task HandleAsync(T message, CancellationToken cancellationToken = default);
}
