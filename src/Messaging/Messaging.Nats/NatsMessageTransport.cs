using System.Runtime.CompilerServices;
using Microsoft.Extensions.Options;
using NATS.Client.Core;
using NATS.Client.JetStream;
using NATS.Client.JetStream.Models;

namespace Messaging.Nats;

public sealed class NatsMessageTransport(INatsConnection connection, IOptions<NatsTransportOptions> options) : IMessageTransport
{
    private const string MessageKeyHeader = "message-key";

    private readonly NatsJSContext jetStream = new((NatsConnection)connection);
    private readonly TopicProvisioningCache provisioningCache = new();
    private readonly NatsTransportOptions transportOptions = options.Value;

    public ValueTask EnsureTopicExistsAsync(Topic topic, CancellationToken cancellationToken) =>
        new(provisioningCache.EnsureProvisionedOnceAsync(topic, ProvisionStreamAsync));

    public async ValueTask SendAsync(OutgoingMessage message, CancellationToken cancellationToken)
    {
        var headers = BuildHeaders(message);
        if (message.Topic.Guarantee == DeliveryGuarantee.LatestValueOnly)
        {
            await connection.PublishAsync(message.Topic.Name, message.Payload.ToArray(), headers, cancellationToken: cancellationToken);
            return;
        }

        await EnsureTopicExistsAsync(message.Topic, cancellationToken);
        var acknowledgement = await jetStream.PublishAsync(
            message.Topic.Name,
            message.Payload.ToArray(),
            headers: headers,
            opts: new NatsJSPubOpts { MsgId = message.MessageId },
            cancellationToken: cancellationToken);
        if (!acknowledgement.Duplicate)
        {
            acknowledgement.EnsureSuccess();
        }
    }

    public IAsyncEnumerable<IncomingMessage> ReceiveAsync(Subscription subscription, CancellationToken cancellationToken) =>
        subscription switch
        {
            { Topic.Guarantee: DeliveryGuarantee.LatestValueOnly } => ReceiveLatestValuesAsync(subscription, cancellationToken),
            { Mode: ConsumptionMode.Competing } => ReceiveFromDurableConsumerAsync(subscription, cancellationToken),
            _ => ReceiveFromOrderedConsumerAsync(subscription, cancellationToken),
        };

    private async IAsyncEnumerable<IncomingMessage> ReceiveLatestValuesAsync(
        Subscription subscription,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var queueGroup = subscription.Mode == ConsumptionMode.Competing ? subscription.ConsumerGroup : null;
        await foreach (var message in connection.SubscribeAsync<byte[]>(subscription.Topic.Name, queueGroup, cancellationToken: cancellationToken))
        {
            yield return new IncomingMessage(
                ReadMessageKey(message.Headers),
                message.Data ?? [],
                ReadHeaders(message.Headers),
                _ => ValueTask.CompletedTask,
                _ => ValueTask.CompletedTask);
        }
    }

    private async IAsyncEnumerable<IncomingMessage> ReceiveFromDurableConsumerAsync(
        Subscription subscription,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await EnsureTopicExistsAsync(subscription.Topic, cancellationToken);
        var consumer = await jetStream.CreateOrUpdateConsumerAsync(
            ToStreamName(subscription.Topic),
            new ConsumerConfig(ToDurableName(subscription.ConsumerGroup))
            {
                AckPolicy = ConsumerConfigAckPolicy.Explicit,
                DeliverPolicy = ConsumerConfigDeliverPolicy.All,
                AckWait = transportOptions.AcknowledgementTimeout,
                MaxDeliver = transportOptions.MaximumDeliveryAttempts,
            },
            cancellationToken);

        await foreach (var message in consumer.ConsumeAsync<byte[]>(cancellationToken: cancellationToken))
        {
            yield return new IncomingMessage(
                ReadMessageKey(message.Headers),
                message.Data ?? [],
                ReadHeaders(message.Headers),
                token => message.AckAsync(cancellationToken: token),
                token => message.NakAsync(delay: transportOptions.RedeliveryDelay, cancellationToken: token));
        }
    }

    private async IAsyncEnumerable<IncomingMessage> ReceiveFromOrderedConsumerAsync(
        Subscription subscription,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await EnsureTopicExistsAsync(subscription.Topic, cancellationToken);
        var consumer = await jetStream.CreateOrderedConsumerAsync(
            ToStreamName(subscription.Topic),
            new NatsJSOrderedConsumerOpts { DeliverPolicy = ConsumerConfigDeliverPolicy.New },
            cancellationToken);

        await foreach (var message in consumer.ConsumeAsync<byte[]>(cancellationToken: cancellationToken))
        {
            yield return new IncomingMessage(
                ReadMessageKey(message.Headers),
                message.Data ?? [],
                ReadHeaders(message.Headers),
                _ => ValueTask.CompletedTask,
                _ => ValueTask.CompletedTask);
        }
    }

    private async Task ProvisionStreamAsync(Topic topic)
    {
        if (topic.Guarantee == DeliveryGuarantee.LatestValueOnly)
        {
            return;
        }

        await jetStream.CreateOrUpdateStreamAsync(new StreamConfig(ToStreamName(topic), [topic.Name])
        {
            Storage = StreamConfigStorage.File,
            Retention = StreamConfigRetention.Limits,
            NumReplicas = transportOptions.StreamReplicas,
            MaxAge = transportOptions.StreamMaxAge,
            DuplicateWindow = TimeSpan.FromMinutes(2),
        });
    }

    private static NatsHeaders BuildHeaders(OutgoingMessage message)
    {
        var headers = new NatsHeaders { [MessageKeyHeader] = message.Key };
        foreach (var (name, value) in message.Headers)
        {
            headers[name] = value;
        }

        return headers;
    }

    private static string ReadMessageKey(NatsHeaders? headers) =>
        headers is not null && headers.TryGetValue(MessageKeyHeader, out var key) ? key.ToString() : string.Empty;

    private static Dictionary<string, string> ReadHeaders(NatsHeaders? headers) =>
        headers?.ToDictionary(header => header.Key, header => header.Value.ToString()) ?? [];

    private static string ToStreamName(Topic topic) => topic.Name.Replace('.', '_').Replace('-', '_').ToUpperInvariant();

    private static string ToDurableName(string consumerGroup) => consumerGroup.Replace('.', '-');
}
