using MassTransit;
using Microsoft.Extensions.Logging;

namespace Interview_Base.Services;

/// <summary>
/// Stub de <see cref="IPublishEndpoint"/> usado cuando no hay un broker
/// configurado (ej. desarrollo local sin RabbitMQ). Registra cada evento
/// publicado en el log y completa inmediatamente.
/// </summary>
internal sealed class NullPublishEndpoint : IPublishEndpoint
{
    private readonly ILogger<NullPublishEndpoint> _logger;

    public NullPublishEndpoint(ILogger<NullPublishEndpoint> logger)
    {
        _logger = logger;
    }

    public Task Publish<T>(T message, CancellationToken cancellationToken = default) where T : class
    {
        _logger.LogDebug("[NullPublishEndpoint] Evento {Event} descartado (no hay bus configurado).", typeof(T).Name);
        return Task.CompletedTask;
    }

    public Task Publish<T>(T message, IPipe<PublishContext<T>> publishPipe, CancellationToken cancellationToken = default) where T : class
        => Publish(message, cancellationToken);

    public Task Publish<T>(T message, IPipe<PublishContext> publishPipe, CancellationToken cancellationToken = default) where T : class
        => Publish(message, cancellationToken);

    public Task Publish(object message, CancellationToken cancellationToken = default)
    {
        _logger.LogDebug("[NullPublishEndpoint] Evento {Event} descartado (no hay bus configurado).", message.GetType().Name);
        return Task.CompletedTask;
    }

    public Task Publish(object message, IPipe<PublishContext> publishPipe, CancellationToken cancellationToken = default)
        => Publish(message, cancellationToken);

    public Task Publish(object message, Type messageType, CancellationToken cancellationToken = default)
    {
        _logger.LogDebug("[NullPublishEndpoint] Evento {Event} descartado (no hay bus configurado).", messageType.Name);
        return Task.CompletedTask;
    }

    public Task Publish(object message, Type messageType, IPipe<PublishContext> publishPipe, CancellationToken cancellationToken = default)
        => Publish(message, messageType, cancellationToken);

    public Task Publish<T>(object values, CancellationToken cancellationToken = default) where T : class
    {
        _logger.LogDebug("[NullPublishEndpoint] Evento {Event} descartado (no hay bus configurado).", typeof(T).Name);
        return Task.CompletedTask;
    }

    public Task Publish<T>(object values, IPipe<PublishContext<T>> publishPipe, CancellationToken cancellationToken = default) where T : class
        => Publish<T>(values, cancellationToken);

    public Task Publish<T>(object values, IPipe<PublishContext> publishPipe, CancellationToken cancellationToken = default) where T : class
        => Publish<T>(values, cancellationToken);

    public ConnectHandle ConnectPublishObserver(IPublishObserver observer) => new NoopConnectHandle();

    private sealed class NoopConnectHandle : ConnectHandle
    {
        public void Disconnect() { }
        public void Dispose() { }
    }
}
