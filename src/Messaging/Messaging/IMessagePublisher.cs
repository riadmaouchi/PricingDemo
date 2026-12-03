namespace Messaging;

public interface IMessagePublisher
{
    ValueTask PublishAsync<TMessage>(Topic topic, string key, TMessage message, CancellationToken cancellationToken);

    ValueTask PublishAsync<TMessage>(Topic topic, string key, TMessage message, IReadOnlyDictionary<string, string> headers, CancellationToken cancellationToken) =>
        PublishAsync(topic, key, message, cancellationToken);

    ValueTask PublishIdempotentlyAsync<TMessage>(Topic topic, string key, string messageId, TMessage message, CancellationToken cancellationToken);
}
