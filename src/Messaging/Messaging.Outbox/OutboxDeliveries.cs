using System.Diagnostics.Metrics;

namespace Messaging.Outbox;

public static class OutboxDeliveries
{
    private static readonly Meter Meter = new("Messaging");

    private static readonly Counter<long> Postponed = Meter.CreateCounter<long>("messaging.outbox_postponements", "{message}", "Outbox messages the broker did not take, kept and sent again later");

    public static void CountPostponed(OutboxMessage message) =>
        Postponed.Add(1, new KeyValuePair<string, object?>("topic", message.TopicName));
}
