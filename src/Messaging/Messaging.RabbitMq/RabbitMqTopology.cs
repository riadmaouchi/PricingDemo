using System.Globalization;

namespace Messaging.RabbitMq;

public static class RabbitMqTopology
{
    public const string AnyRoutingKey = "";
    public const string StreamOffsetArgument = "x-stream-offset";
    private const int UnlimitedDeliveries = -1;

    public static string ExchangeOf(Topic topic) => topic.Name;

    public static string HistoryOf(Topic topic) => $"{topic.Name}.history";

    public static string QueueOf(Subscription subscription) => $"{subscription.Topic.Name}.{subscription.ConsumerGroup}";

    public static string CaughtUpMarkerOf(Subscription subscription) => $"{QueueOf(subscription)}.caught-up";

    public static Dictionary<string, object?> HistoryArguments(RabbitMqTransportOptions options) => new()
    {
        ["x-queue-type"] = "stream",
        ["x-max-age"] = string.Create(CultureInfo.InvariantCulture, $"{(long)options.DurableRetention.TotalSeconds}s"),
        ["x-stream-max-segment-size-bytes"] = options.HistorySegmentBytes,
        ["x-initial-cluster-size"] = options.QueueReplicas,
    };

    public static Dictionary<string, object?> DurableQueueArguments(RabbitMqTransportOptions options) => new()
    {
        ["x-queue-type"] = "quorum",
        ["x-delivery-limit"] = UnlimitedDeliveries,
        ["x-quorum-initial-group-size"] = options.QueueReplicas,
    };

    public static Dictionary<string, object?> LatestValueQueueArguments(RabbitMqTransportOptions options) => new()
    {
        ["x-message-ttl"] = (long)options.LatestValueLifetime.TotalMilliseconds,
    };

    public static Dictionary<string, object?> SharedLatestValueQueueArguments(RabbitMqTransportOptions options) =>
        new(LatestValueQueueArguments(options))
        {
            ["x-expires"] = (long)options.UnusedLatestValueQueueLifetime.TotalMilliseconds,
        };
}
