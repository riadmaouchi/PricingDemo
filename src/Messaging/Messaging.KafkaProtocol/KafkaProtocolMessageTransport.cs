using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using Confluent.Kafka;
using Confluent.Kafka.Admin;
using Microsoft.Extensions.Options;

namespace Messaging.KafkaProtocol;

public sealed class KafkaProtocolMessageTransport : IMessageTransport, IDisposable
{
    private const string MessageIdHeader = "message-id";

    private readonly KafkaProtocolOptions transportOptions;
    private readonly IProducer<string, byte[]> producer;
    private readonly IAdminClient adminClient;
    private readonly TopicProvisioningCache provisioningCache = new();
    private readonly TimeProvider timeProvider;

    public static readonly TimeSpan DeliveryTimeout = TimeSpan.FromSeconds(30);

    public KafkaProtocolMessageTransport(IOptions<KafkaProtocolOptions> options, TimeProvider timeProvider)
    {
        transportOptions = options.Value;
        this.timeProvider = timeProvider;
        var producerConfig = new ProducerConfig { Acks = Acks.All, EnableIdempotence = true, LingerMs = 5, MessageTimeoutMs = (int)DeliveryTimeout.TotalMilliseconds };
        transportOptions.Authenticate(producerConfig);
        producer = new ProducerBuilder<string, byte[]>(producerConfig).Build();
        var adminConfig = new AdminClientConfig();
        transportOptions.Authenticate(adminConfig);
        adminClient = new AdminClientBuilder(adminConfig).Build();
    }

    public ValueTask EnsureTopicExistsAsync(Topic topic, CancellationToken cancellationToken) =>
        transportOptions.ProvisionsTopics ? new(provisioningCache.EnsureProvisionedOnceAsync(topic, ProvisionTopicAsync)) : ValueTask.CompletedTask;

    public async ValueTask SendAsync(OutgoingMessage message, CancellationToken cancellationToken)
    {
        await EnsureTopicExistsAsync(message.Topic, cancellationToken);
        var headers = new Headers { { MessageIdHeader, Encoding.UTF8.GetBytes(message.MessageId) } };
        foreach (var (name, value) in message.Headers)
        {
            headers.Add(name, Encoding.UTF8.GetBytes(value));
        }

        await producer.ProduceAsync(
            message.Topic.Name,
            new Message<string, byte[]> { Key = message.Key, Value = message.Payload.ToArray(), Headers = headers },
            cancellationToken);
    }

    public async IAsyncEnumerable<IncomingMessage> ReceiveAsync(
        Subscription subscription,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await EnsureTopicExistsAsync(subscription.Topic, cancellationToken);
        using var consumer = BuildConsumer(subscription);
        consumer.Subscribe(subscription.Topic.Name);
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var result = await Task.Run(() => consumer.Consume(cancellationToken), cancellationToken);
                if (result?.Message is null)
                {
                    continue;
                }

                yield return new IncomingMessage(
                    result.Message.Key ?? string.Empty,
                    result.Message.Value ?? [],
                    ReadHeaders(result.Message.Headers),
                    _ => StoreAcknowledgedOffset(consumer, result, subscription),
                    token => RewindToOffsetAsync(consumer, result, token));
            }
        }
        finally
        {
            consumer.Close();
        }
    }

    public void Dispose()
    {
        producer.Flush(TimeSpan.FromSeconds(5));
        producer.Dispose();
        adminClient.Dispose();
    }

    private IConsumer<string, byte[]> BuildConsumer(Subscription subscription)
    {
        var isCompeting = subscription.Mode == ConsumptionMode.Competing;
        var consumerConfig = new ConsumerConfig
        {
            GroupId = isCompeting ? subscription.ConsumerGroup : $"{subscription.ConsumerGroup}.{transportOptions.InstanceId}",
            EnableAutoCommit = isCompeting,
            EnableAutoOffsetStore = false,
            AutoCommitIntervalMs = (int)transportOptions.AcknowledgementCommitInterval.TotalMilliseconds,
            AutoOffsetReset = isCompeting ? AutoOffsetReset.Earliest : AutoOffsetReset.Latest,
        };
        transportOptions.Authenticate(consumerConfig);
        return new ConsumerBuilder<string, byte[]>(consumerConfig).Build();
    }

    private static ValueTask StoreAcknowledgedOffset(IConsumer<string, byte[]> consumer, ConsumeResult<string, byte[]> result, Subscription subscription)
    {
        if (subscription.Mode == ConsumptionMode.Competing)
        {
            consumer.StoreOffset(result);
        }

        return ValueTask.CompletedTask;
    }

    private async ValueTask RewindToOffsetAsync(IConsumer<string, byte[]> consumer, ConsumeResult<string, byte[]> result, CancellationToken cancellationToken)
    {
        await Task.Delay(transportOptions.RedeliveryDelay, timeProvider, cancellationToken);
        consumer.Seek(result.TopicPartitionOffset);
    }

    private async Task ProvisionTopicAsync(Topic topic)
    {
        var configuration = topic.Guarantee == DeliveryGuarantee.LatestValueOnly
            ? new Dictionary<string, string> { ["cleanup.policy"] = "compact" }
            : new Dictionary<string, string>
            {
                ["retention.ms"] = ((long)transportOptions.DurableRetention.TotalMilliseconds).ToString(CultureInfo.InvariantCulture),
            };
        try
        {
            await adminClient.CreateTopicsAsync(
            [
                new TopicSpecification
                {
                    Name = topic.Name,
                    NumPartitions = transportOptions.PartitionCount,
                    ReplicationFactor = transportOptions.ReplicationFactor,
                    Configs = configuration,
                },
            ]);
        }
        catch (CreateTopicsException exception) when (exception.Results.TrueForAll(result => result.Error.Code == ErrorCode.TopicAlreadyExists))
        {
            return;
        }
    }

    private static Dictionary<string, string> ReadHeaders(Headers? headers) =>
        headers?.ToDictionary(header => header.Key, header => Encoding.UTF8.GetString(header.GetValueBytes())) ?? [];
}
