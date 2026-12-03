namespace Messaging;

public sealed class MessagePublisher(IMessageTransport transport, MessageSerializers serializers) : IMessagePublisher
{
    public ValueTask PublishAsync<TMessage>(Topic topic, string key, TMessage message, CancellationToken cancellationToken) =>
        PublishIdempotentlyAsync(topic, key, Guid.CreateVersion7().ToString(), message, cancellationToken);

    public ValueTask PublishAsync<TMessage>(Topic topic, string key, TMessage message, IReadOnlyDictionary<string, string> headers, CancellationToken cancellationToken)
    {
        var withTrace = new Dictionary<string, string>(TraceContextPropagation.CaptureCurrentTraceHeaders());
        foreach (var (name, value) in headers)
        {
            withTrace[name] = value;
        }

        return transport.SendAsync(new OutgoingMessage(topic, key, Guid.CreateVersion7().ToString(), serializers.For(topic).Serialize(message), withTrace), cancellationToken);
    }

    public ValueTask PublishIdempotentlyAsync<TMessage>(Topic topic, string key, string messageId, TMessage message, CancellationToken cancellationToken)
    {
        var outgoing = new OutgoingMessage(
            topic,
            key,
            messageId,
            serializers.For(topic).Serialize(message),
            TraceContextPropagation.CaptureCurrentTraceHeaders());
        return transport.SendAsync(outgoing, cancellationToken);
    }
}
