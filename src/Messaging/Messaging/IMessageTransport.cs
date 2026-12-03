namespace Messaging;

public interface IMessageTransport
{
    ValueTask EnsureTopicExistsAsync(Topic topic, CancellationToken cancellationToken);

    ValueTask SendAsync(OutgoingMessage message, CancellationToken cancellationToken);

    IAsyncEnumerable<IncomingMessage> ReceiveAsync(Subscription subscription, CancellationToken cancellationToken);
}
