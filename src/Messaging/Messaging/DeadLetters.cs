using System.Diagnostics.Metrics;
using System.Security.Cryptography;

namespace Messaging;

public static class DeadLetters
{
    public const string OriginalTopicHeader = "dead-letter-original-topic";
    public const string ConsumerGroupHeader = "dead-letter-consumer-group";
    public const string ReasonHeader = "dead-letter-reason";
    public const string AttemptsHeader = "dead-letter-attempts";

    public static readonly Topic Topic = new("messaging.dead-letters", DeliveryGuarantee.Durable);

    private static readonly Meter Meter = new("Messaging");

    private static readonly Counter<long> DeadLettered = Meter.CreateCounter<long>("messaging.dead_letters", "{message}", "Messages no handling attempt could process, moved to the dead-letter topic");

    private static readonly Counter<long> Redelivered = Meter.CreateCounter<long>("messaging.redeliveries", "{message}", "Messages rejected for redelivery after a failed handling attempt");

    public static string IdentityOf(IncomingMessage incoming) =>
        $"{incoming.Key}:{Convert.ToHexString(SHA256.HashData(incoming.Payload.Span))}";

    public static OutgoingMessage Of(IncomingMessage incoming, Subscription subscription, string reason, int attempts)
    {
        var headers = new Dictionary<string, string>(incoming.Headers)
        {
            [OriginalTopicHeader] = subscription.Topic.Name,
            [ConsumerGroupHeader] = subscription.ConsumerGroup,
            [ReasonHeader] = reason,
            [AttemptsHeader] = attempts.ToString(System.Globalization.CultureInfo.InvariantCulture),
        };
        var messageId = Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes($"{subscription.Topic.Name}|{subscription.ConsumerGroup}|{IdentityOf(incoming)}")));
        return new OutgoingMessage(Topic, incoming.Key, messageId, incoming.Payload, headers);
    }

    public static void CountDeadLettered(Subscription subscription) =>
        DeadLettered.Add(1, new KeyValuePair<string, object?>("topic", subscription.Topic.Name), new KeyValuePair<string, object?>("consumer_group", subscription.ConsumerGroup));

    public static void CountRedelivered(Subscription subscription) =>
        Redelivered.Add(1, new KeyValuePair<string, object?>("topic", subscription.Topic.Name), new KeyValuePair<string, object?>("consumer_group", subscription.ConsumerGroup));
}
