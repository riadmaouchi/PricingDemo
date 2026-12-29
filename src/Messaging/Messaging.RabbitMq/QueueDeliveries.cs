using System.Threading.Channels;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace Messaging.RabbitMq;

public sealed record QueueDelivery(ulong Tag, IReadOnlyBasicProperties Properties, ReadOnlyMemory<byte> Payload);

public sealed class QueueDeliveries(IChannel channel) : AsyncDefaultBasicConsumer(channel)
{
    private readonly Channel<QueueDelivery> received = System.Threading.Channels.Channel.CreateUnbounded<QueueDelivery>();

    public IAsyncEnumerable<QueueDelivery> ReadAllAsync(CancellationToken cancellationToken) => received.Reader.ReadAllAsync(cancellationToken);

    public override async Task HandleBasicDeliverAsync(
        string consumerTag,
        ulong deliveryTag,
        bool redelivered,
        string exchange,
        string routingKey,
        IReadOnlyBasicProperties properties,
        ReadOnlyMemory<byte> body,
        CancellationToken cancellationToken = default) =>
        await received.Writer.WriteAsync(new QueueDelivery(deliveryTag, properties, body.ToArray()), cancellationToken);

    protected override Task OnCancelAsync(string[] consumerTags, CancellationToken cancellationToken = default)
    {
        Interrupt("the broker cancelled the consumer");
        return base.OnCancelAsync(consumerTags, cancellationToken);
    }

    public override Task HandleChannelShutdownAsync(object channel, ShutdownEventArgs reason)
    {
        Interrupt(reason.ReplyText);
        return base.HandleChannelShutdownAsync(channel, reason);
    }

    private void Interrupt(string reason) =>
        received.Writer.TryComplete(new RabbitMqDeliveryInterruptedException($"RabbitMQ stopped delivering: {reason}."));
}

public sealed class RabbitMqDeliveryInterruptedException(string message) : Exception(message);
