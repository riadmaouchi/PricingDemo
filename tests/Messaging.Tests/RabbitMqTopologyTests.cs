using System.Text;
using Messaging.RabbitMq;
using RabbitMQ.Client;

namespace Messaging.Tests;

public sealed class RabbitMqTopologyTests
{
    private static readonly Topic Trades = new("quoting.trades-executed", DeliveryGuarantee.Durable);

    [Fact]
    public void A_group_has_its_own_queue_beside_the_history_of_its_topic()
    {
        var subscription = new Subscription(Trades, "positions", ConsumptionMode.Competing);

        RabbitMqTopology.ExchangeOf(Trades).ShouldBe("quoting.trades-executed");
        RabbitMqTopology.HistoryOf(Trades).ShouldBe("quoting.trades-executed.history");
        RabbitMqTopology.QueueOf(subscription).ShouldBe("quoting.trades-executed.positions");
        RabbitMqTopology.CaughtUpMarkerOf(subscription).ShouldBe("quoting.trades-executed.positions.caught-up");
    }

    [Fact]
    public void Durable_messages_are_replicated_kept_for_their_retention_and_redelivered_without_a_limit()
    {
        var options = new RabbitMqTransportOptions { QueueReplicas = 3, DurableRetention = TimeSpan.FromHours(2), HistorySegmentBytes = 1_000 };

        RabbitMqTopology.HistoryArguments(options).ShouldBe(new Dictionary<string, object?>
        {
            ["x-queue-type"] = "stream",
            ["x-max-age"] = "7200s",
            ["x-stream-max-segment-size-bytes"] = 1_000L,
            ["x-initial-cluster-size"] = 3,
        }, ignoreOrder: true);
        RabbitMqTopology.DurableQueueArguments(options).ShouldBe(new Dictionary<string, object?>
        {
            ["x-queue-type"] = "quorum",
            ["x-delivery-limit"] = -1,
            ["x-quorum-initial-group-size"] = 3,
        }, ignoreOrder: true);
    }

    [Fact]
    public void An_obsolete_price_leaves_its_queue_and_a_shared_queue_nobody_reads_disappears()
    {
        var options = new RabbitMqTransportOptions { LatestValueLifetime = TimeSpan.FromSeconds(2), UnusedLatestValueQueueLifetime = TimeSpan.FromMinutes(1) };

        RabbitMqTopology.LatestValueQueueArguments(options).ShouldBe(new Dictionary<string, object?> { ["x-message-ttl"] = 2_000L });
        RabbitMqTopology.SharedLatestValueQueueArguments(options)
            .ShouldBe(new Dictionary<string, object?> { ["x-message-ttl"] = 2_000L, ["x-expires"] = 60_000L }, ignoreOrder: true);
    }

    [Theory]
    [InlineData(DeliveryGuarantee.Durable, true)]
    [InlineData(DeliveryGuarantee.LatestValueOnly, false)]
    public void Only_durable_messages_are_written_to_disk(DeliveryGuarantee guarantee, bool persistent)
    {
        var message = new OutgoingMessage(new Topic("topic", guarantee), "BTC", "message-1", Encoding.UTF8.GetBytes("payload"), new Dictionary<string, string> { ["traceparent"] = "00-1" });

        var properties = RabbitMqMessageProperties.Of(message);

        (properties.MessageId, properties.Persistent).ShouldBe(("message-1", persistent));
        RabbitMqMessageProperties.KeyOf(properties).ShouldBe("BTC");
        RabbitMqMessageProperties.TextHeadersOf(properties)["traceparent"].ShouldBe("00-1");
        RabbitMqMessageProperties.HistoryReadUntil(properties).ShouldBeNull();
    }

    [Fact]
    public void A_message_copied_from_the_history_keeps_its_identity_and_loses_what_the_stream_added()
    {
        var kept = new BasicProperties
        {
            MessageId = "trade-1",
            Headers = new Dictionary<string, object?> { ["message-key"] = Encoding.UTF8.GetBytes("BTC"), ["x-stream-offset"] = 12L },
        };

        var copy = RabbitMqMessageProperties.CopiedFromHistory(kept);

        (copy.MessageId, copy.Persistent).ShouldBe(("trade-1", true));
        copy.Headers.ShouldBe(new Dictionary<string, object?> { ["message-key"] = "BTC" });
    }

    [Fact]
    public void The_end_of_a_reading_is_told_apart_from_every_message()
    {
        RabbitMqMessageProperties.HistoryReadUntil(RabbitMqMessageProperties.EndOfHistory("reading-1")).ShouldBe("reading-1");
        RabbitMqMessageProperties.KeyOf(new BasicProperties()).ShouldBeEmpty();
    }
}
