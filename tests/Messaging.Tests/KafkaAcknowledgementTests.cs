using Confluent.Kafka;
using Messaging.KafkaProtocol;

namespace Messaging.Tests;

public sealed class KafkaAcknowledgementTests
{
    [Fact]
    public void An_acknowledgement_reaches_the_consumer_of_an_open_subscription()
    {
        var acknowledged = 0;

        KafkaProtocolMessageTransport.WhileTheSubscriptionIsOpen(() => acknowledged++).ShouldBeTrue();

        acknowledged.ShouldBe(1);
    }

    [Fact]
    public void An_acknowledgement_after_the_subscription_ended_is_dropped_so_the_message_is_delivered_again()
    {
        KafkaProtocolMessageTransport.WhileTheSubscriptionIsOpen(() => throw new ObjectDisposedException("consumer")).ShouldBeFalse();
        KafkaProtocolMessageTransport.WhileTheSubscriptionIsOpen(() => throw new KafkaException(Confluent.Kafka.ErrorCode.Local_State)).ShouldBeFalse();
        Should.Throw<InvalidOperationException>(() => KafkaProtocolMessageTransport.WhileTheSubscriptionIsOpen(() => throw new InvalidOperationException("bug")));
    }
}
