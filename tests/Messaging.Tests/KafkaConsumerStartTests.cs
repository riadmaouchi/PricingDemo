using Confluent.Kafka;
using Messaging.KafkaProtocol;

namespace Messaging.Tests;

public sealed class KafkaConsumerStartTests
{
    [Theory]
    [InlineData(DeliveryGuarantee.Durable, ConsumptionMode.Competing, AutoOffsetReset.Earliest)]
    [InlineData(DeliveryGuarantee.Durable, ConsumptionMode.Broadcast, AutoOffsetReset.Latest)]
    [InlineData(DeliveryGuarantee.LatestValueOnly, ConsumptionMode.Competing, AutoOffsetReset.Latest)]
    [InlineData(DeliveryGuarantee.LatestValueOnly, ConsumptionMode.Broadcast, AutoOffsetReset.Latest)]
    public void Only_a_group_that_shares_durable_messages_starts_with_those_it_missed(DeliveryGuarantee guarantee, ConsumptionMode mode, AutoOffsetReset start) =>
        KafkaProtocolMessageTransport.WhereANewConsumerStarts(new Subscription(new Topic("market-data.venue-spot-ticks", guarantee), "pricing-engine", mode)).ShouldBe(start);
}
