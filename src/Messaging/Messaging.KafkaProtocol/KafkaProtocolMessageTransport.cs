using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using Confluent.Kafka;
using Confluent.Kafka.Admin;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Messaging.KafkaProtocol;

public sealed partial class KafkaProtocolMessageTransport : IMessageTransport, IDisposable
{
    private const string MessageIdHeader = "message-id";

    private readonly KafkaProtocolOptions transportOptions;
    private readonly IProducer<string, byte[]> producer;
    private readonly IAdminClient adminClient;
    private readonly TopicProvisioningCache provisioningCache = new();
    private readonly TimeProvider timeProvider;
    private readonly ILogger<KafkaProtocolMessageTransport> logger;

    public static readonly TimeSpan DeliveryTimeout = TimeSpan.FromSeconds(30);

    private static readonly TimeSpan MetadataTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan PauseBeforeAskingForPartitionsAgain = TimeSpan.FromMilliseconds(250);

    public KafkaProtocolMessageTransport(IOptions<KafkaProtocolOptions> options, TimeProvider timeProvider, ILogger<KafkaProtocolMessageTransport> logger)
    {
        transportOptions = options.Value;
        this.timeProvider = timeProvider;
        this.logger = logger;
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
        await StartReadingAsync(consumer, subscription, cancellationToken);
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var result = await Task.Run(() => consumer.Consume(cancellationToken), cancellationToken);
                if (result?.Message is null)
                {
                    continue;
                }

                yield return IncomingMessageOf(consumer, result, subscription);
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

    public static AutoOffsetReset WhereANewConsumerStarts(Subscription subscription) =>
        subscription is { Mode: ConsumptionMode.Competing, Topic.Guarantee: DeliveryGuarantee.Durable } ? AutoOffsetReset.Earliest : AutoOffsetReset.Latest;

    private IConsumer<string, byte[]> BuildConsumer(Subscription subscription)
    {
        var isCompeting = subscription.Mode == ConsumptionMode.Competing;
        var consumerConfig = new ConsumerConfig
        {
            GroupId = isCompeting ? subscription.ConsumerGroup : $"{subscription.ConsumerGroup}.{transportOptions.InstanceId}",
            EnableAutoCommit = isCompeting,
            EnableAutoOffsetStore = false,
            AutoCommitIntervalMs = (int)transportOptions.AcknowledgementCommitInterval.TotalMilliseconds,
            AutoOffsetReset = WhereANewConsumerStarts(subscription),
        };
        transportOptions.Authenticate(consumerConfig);
        return new ConsumerBuilder<string, byte[]>(consumerConfig)
            .SetErrorHandler((_, error) => LogConsumerError(consumerConfig.GroupId, error.Code, error.Reason))
            .SetPartitionsAssignedHandler((_, partitions) => LogPartitionsAssigned(consumerConfig.GroupId, partitions.Count, subscription.Topic.Name))
            .SetPartitionsRevokedHandler((_, partitions) => LogPartitionsRevoked(consumerConfig.GroupId, partitions.Count, subscription.Topic.Name))
            .Build();
    }

    private async Task StartReadingAsync(IConsumer<string, byte[]> consumer, Subscription subscription, CancellationToken cancellationToken)
    {
        if (subscription.Mode == ConsumptionMode.Competing)
        {
            consumer.Subscribe(subscription.Topic.Name);
            return;
        }

        var partitions = await PartitionsOfAsync(subscription.Topic.Name, cancellationToken);
        consumer.Assign(EveryPartitionFromItsEnd(subscription.Topic.Name, partitions));
        LogEveryPartitionTaken(consumer.Name, partitions.Count, subscription.Topic.Name);
    }

    public static IReadOnlyList<TopicPartitionOffset> EveryPartitionFromItsEnd(string topicName, IReadOnlyList<int> partitions) =>
        [.. partitions.Select(partition => new TopicPartitionOffset(topicName, partition, Offset.End))];

    private async Task<IReadOnlyList<int>> PartitionsOfAsync(string topicName, CancellationToken cancellationToken)
    {
        while (true)
        {
            var metadata = await Task.Run(() => adminClient.GetMetadata(topicName, MetadataTimeout), cancellationToken);
            if (metadata.Topics.Find(topic => topic.Topic == topicName) is { Partitions.Count: > 0 } described)
            {
                return [.. described.Partitions.Select(partition => partition.PartitionId)];
            }

            await Task.Delay(PauseBeforeAskingForPartitionsAgain, timeProvider, cancellationToken);
        }
    }

    private IncomingMessage IncomingMessageOf(IConsumer<string, byte[]> consumer, ConsumeResult<string, byte[]> result, Subscription subscription) =>
        new(
            result.Message.Key ?? string.Empty,
            result.Message.Value ?? [],
            ReadHeaders(result.Message.Headers),
            _ => StoreAcknowledgedOffset(consumer, result, subscription),
            token => RewindToOffsetAsync(consumer, result, token));

    private static ValueTask StoreAcknowledgedOffset(IConsumer<string, byte[]> consumer, ConsumeResult<string, byte[]> result, Subscription subscription)
    {
        if (subscription.Mode == ConsumptionMode.Competing)
        {
            WhileTheSubscriptionIsOpen(() => consumer.StoreOffset(result));
        }

        return ValueTask.CompletedTask;
    }

    private async ValueTask RewindToOffsetAsync(IConsumer<string, byte[]> consumer, ConsumeResult<string, byte[]> result, CancellationToken cancellationToken)
    {
        await Task.Delay(transportOptions.RedeliveryDelay, timeProvider, cancellationToken);
        WhileTheSubscriptionIsOpen(() => consumer.Seek(result.TopicPartitionOffset));
    }

    public static bool WhileTheSubscriptionIsOpen(Action onTheConsumer)
    {
        try
        {
            onTheConsumer();
            return true;
        }
        catch (Exception exception) when (exception is ObjectDisposedException or KafkaException)
        {
            return false;
        }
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
        }
    }

    private static Dictionary<string, string> ReadHeaders(Headers? headers) =>
        headers?.ToDictionary(header => header.Key, header => Encoding.UTF8.GetString(header.GetValueBytes())) ?? [];

    [LoggerMessage(Level = LogLevel.Warning, Message = "The consumer group {ConsumerGroup} met a broker error {ErrorCode}: {Reason}")]
    private partial void LogConsumerError(string consumerGroup, ErrorCode errorCode, string reason);

    [LoggerMessage(Level = LogLevel.Information, Message = "The consumer group {ConsumerGroup} was assigned {PartitionCount} partitions of {TopicName}")]
    private partial void LogPartitionsAssigned(string consumerGroup, int partitionCount, string topicName);

    [LoggerMessage(Level = LogLevel.Information, Message = "The broadcast subscriber {SubscriberName} took the {PartitionCount} partitions of {TopicName}")]
    private partial void LogEveryPartitionTaken(string subscriberName, int partitionCount, string topicName);

    [LoggerMessage(Level = LogLevel.Information, Message = "The consumer group {ConsumerGroup} gave back {PartitionCount} partitions of {TopicName}")]
    private partial void LogPartitionsRevoked(string consumerGroup, int partitionCount, string topicName);
}
