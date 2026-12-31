using System.Runtime.CompilerServices;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Exceptions;

namespace Messaging.RabbitMq;

public sealed class RabbitMqMessageTransport : IMessageTransport, IAsyncDisposable
{
    private const int MostRefusals = 3;

    private static readonly CreateChannelOptions WaitingForConfirmations = new(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true);
    private static readonly CreateChannelOptions WithoutConfirmations = new(publisherConfirmationsEnabled: false, publisherConfirmationTrackingEnabled: false);

    private readonly RabbitMqTransportOptions transportOptions;
    private readonly SharedConnection<IConnection> connection;
    private readonly TopicProvisioningCache provisioningCache = new();
    private readonly PublishingChannels durableChannels;
    private readonly PublishingChannels latestValueChannels;

    public RabbitMqMessageTransport(IConnectionFactory brokers, IOptions<RabbitMqTransportOptions> options)
    {
        transportOptions = options.Value;
        connection = new SharedConnection<IConnection>(() => brokers.CreateConnectionAsync(), open => open.IsOpen);
        durableChannels = new PublishingChannels(cancellationToken => OpenChannelAsync(WaitingForConfirmations, cancellationToken));
        latestValueChannels = new PublishingChannels(cancellationToken => OpenChannelAsync(WithoutConfirmations, cancellationToken));
    }

    public ValueTask EnsureTopicExistsAsync(Topic topic, CancellationToken cancellationToken) =>
        new(provisioningCache.EnsureProvisionedOnceAsync(topic, ProvisionTopicAsync));

    public async ValueTask SendAsync(OutgoingMessage message, CancellationToken cancellationToken)
    {
        await EnsureTopicExistsAsync(message.Topic, cancellationToken);
        var refusals = 0;
        while (!await IsAcceptedAsync(message, isLastAttempt: refusals == MostRefusals - 1, cancellationToken))
        {
            refusals++;
        }
    }

    public async IAsyncEnumerable<IncomingMessage> ReceiveAsync(Subscription subscription, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await EnsureTopicExistsAsync(subscription.Topic, cancellationToken);
        await using var channel = await OpenChannelAsync(WithoutConfirmations, cancellationToken);
        var queue = await QueueFollowingAsync(subscription, channel, cancellationToken);
        var redelivers = subscription.Topic.Guarantee == DeliveryGuarantee.Durable;
        await foreach (var delivery in ConsumeAsync(channel, queue, arguments: null, cancellationToken))
        {
            yield return IncomingFrom(channel, delivery, redelivers);
        }
    }

    public async ValueTask DisposeAsync()
    {
        await durableChannels.DisposeAsync();
        await latestValueChannels.DisposeAsync();
        if (connection.Current is { IsCompletedSuccessfully: true } opened)
        {
            await (await opened).DisposeAsync();
        }
    }

    private async Task<bool> IsAcceptedAsync(OutgoingMessage message, bool isLastAttempt, CancellationToken cancellationToken)
    {
        var channels = message.Topic.Guarantee == DeliveryGuarantee.Durable ? durableChannels : latestValueChannels;
        try
        {
            await channels.PublishAsync(
                async channel => await channel.BasicPublishAsync(
                    RabbitMqTopology.ExchangeOf(message.Topic),
                    RabbitMqTopology.AnyRoutingKey,
                    mandatory: false,
                    RabbitMqMessageProperties.Of(message),
                    message.Payload,
                    cancellationToken),
                cancellationToken);
            return true;
        }
        catch (PublishException) when (!isLastAttempt)
        {
            return false;
        }
    }

    private static IncomingMessage IncomingFrom(IChannel channel, QueueDelivery delivery, bool redelivers) => new(
        RabbitMqMessageProperties.KeyOf(delivery.Properties),
        delivery.Payload,
        RabbitMqMessageProperties.TextHeadersOf(delivery.Properties),
        token => channel.BasicAckAsync(delivery.Tag, multiple: false, token),
        token => channel.BasicNackAsync(delivery.Tag, multiple: false, requeue: redelivers, token));

    private async Task<IChannel> OpenChannelAsync(CreateChannelOptions channelOptions, CancellationToken cancellationToken)
    {
        var opened = await connection.OpenAsync().WaitAsync(cancellationToken);
        return await opened.CreateChannelAsync(channelOptions, cancellationToken);
    }

    private async Task ProvisionTopicAsync(Topic topic)
    {
        await using var channel = await OpenChannelAsync(WithoutConfirmations, CancellationToken.None);
        await channel.ExchangeDeclareAsync(RabbitMqTopology.ExchangeOf(topic), ExchangeType.Fanout, durable: true);
        if (topic.Guarantee == DeliveryGuarantee.LatestValueOnly || await QueueExistsAsync(RabbitMqTopology.HistoryOf(topic), CancellationToken.None))
        {
            return;
        }

        await DeclareBoundQueueAsync(channel, RabbitMqTopology.HistoryOf(topic), topic, RabbitMqTopology.HistoryArguments(transportOptions), CancellationToken.None);
    }

    private async Task<string> QueueFollowingAsync(Subscription subscription, IChannel channel, CancellationToken cancellationToken)
    {
        if (subscription.Mode == ConsumptionMode.Broadcast)
        {
            var arguments = subscription.Topic.Guarantee == DeliveryGuarantee.LatestValueOnly ? RabbitMqTopology.LatestValueQueueArguments(transportOptions) : null;
            var own = await channel.QueueDeclareAsync(string.Empty, durable: false, exclusive: true, autoDelete: true, arguments, cancellationToken: cancellationToken);
            await channel.QueueBindAsync(own.QueueName, RabbitMqTopology.ExchangeOf(subscription.Topic), RabbitMqTopology.AnyRoutingKey, cancellationToken: cancellationToken);
            return own.QueueName;
        }

        var shared = RabbitMqTopology.QueueOf(subscription);
        if (subscription.Topic.Guarantee == DeliveryGuarantee.LatestValueOnly)
        {
            await DeclareBoundQueueAsync(channel, shared, subscription.Topic, RabbitMqTopology.SharedLatestValueQueueArguments(transportOptions), cancellationToken);
        }
        else if (!await QueueExistsAsync(RabbitMqTopology.CaughtUpMarkerOf(subscription), cancellationToken))
        {
            await StartFromTheHistoryAsync(subscription, channel, cancellationToken);
        }

        return shared;
    }

    private async Task StartFromTheHistoryAsync(Subscription subscription, IChannel channel, CancellationToken cancellationToken)
    {
        var queue = RabbitMqTopology.QueueOf(subscription);
        if (!await QueueExistsAsync(queue, cancellationToken))
        {
            await DeclareBoundQueueAsync(channel, queue, subscription.Topic, RabbitMqTopology.DurableQueueArguments(transportOptions), cancellationToken);
        }

        await CopyHistoryAsync(RabbitMqTopology.HistoryOf(subscription.Topic), queue, cancellationToken);
        await channel.QueueDeclareAsync(RabbitMqTopology.CaughtUpMarkerOf(subscription), durable: true, exclusive: false, autoDelete: false, cancellationToken: cancellationToken);
    }

    private async Task CopyHistoryAsync(string history, string queue, CancellationToken cancellationToken)
    {
        var reading = Guid.CreateVersion7().ToString();
        await PublishToQueueAsync(history, RabbitMqMessageProperties.EndOfHistory(reading), ReadOnlyMemory<byte>.Empty, cancellationToken);
        await using var reader = await OpenChannelAsync(WithoutConfirmations, cancellationToken);
        var fromTheStart = new Dictionary<string, object?> { [RabbitMqTopology.StreamOffsetArgument] = "first" };
        await foreach (var delivery in ConsumeAsync(reader, history, fromTheStart, cancellationToken))
        {
            await reader.BasicAckAsync(delivery.Tag, multiple: false, cancellationToken);
            var endOfAReading = RabbitMqMessageProperties.HistoryReadUntil(delivery.Properties);
            if (endOfAReading == reading)
            {
                return;
            }

            if (endOfAReading is null)
            {
                await PublishToQueueAsync(queue, RabbitMqMessageProperties.CopiedFromHistory(delivery.Properties), delivery.Payload, cancellationToken);
            }
        }
    }

    private Task PublishToQueueAsync(string queue, BasicProperties properties, ReadOnlyMemory<byte> payload, CancellationToken cancellationToken) =>
        durableChannels.PublishAsync(
            async channel => await channel.BasicPublishAsync(string.Empty, queue, mandatory: true, properties, payload, cancellationToken),
            cancellationToken);

    private async IAsyncEnumerable<QueueDelivery> ConsumeAsync(IChannel channel, string queue, Dictionary<string, object?>? arguments, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await channel.BasicQosAsync(prefetchSize: 0, transportOptions.UnacknowledgedMessages, global: false, cancellationToken);
        var deliveries = new QueueDeliveries(channel);
        await channel.BasicConsumeAsync(queue, autoAck: false, consumerTag: string.Empty, noLocal: false, exclusive: false, arguments, deliveries, cancellationToken);
        await foreach (var delivery in deliveries.ReadAllAsync(cancellationToken))
        {
            yield return delivery;
        }
    }

    private async Task<bool> QueueExistsAsync(string queue, CancellationToken cancellationToken)
    {
        await using var channel = await OpenChannelAsync(WithoutConfirmations, cancellationToken);
        try
        {
            await channel.QueueDeclarePassiveAsync(queue, cancellationToken);
            return true;
        }
        catch (OperationInterruptedException missing) when (missing.ShutdownReason?.ReplyCode == Constants.NotFound)
        {
            return false;
        }
    }

    private static async Task DeclareBoundQueueAsync(IChannel channel, string queue, Topic topic, Dictionary<string, object?> arguments, CancellationToken cancellationToken)
    {
        await channel.QueueDeclareAsync(queue, durable: true, exclusive: false, autoDelete: false, arguments, cancellationToken: cancellationToken);
        await channel.QueueBindAsync(queue, RabbitMqTopology.ExchangeOf(topic), RabbitMqTopology.AnyRoutingKey, cancellationToken: cancellationToken);
    }
}
