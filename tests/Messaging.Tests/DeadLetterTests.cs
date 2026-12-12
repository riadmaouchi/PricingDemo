using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Channels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Messaging.Tests;

public sealed class DeadLetterTests
{
    private static readonly Topic TradesExecuted = new("quoting.trades-executed", DeliveryGuarantee.Durable);
    private static readonly Subscription Positions = new(TradesExecuted, "positions", ConsumptionMode.Competing);

    private sealed class RedeliveringBroker(bool deadLettersReachable = true) : IMessageTransport
    {
        private readonly Channel<(string Key, byte[] Payload)> deliveries = Channel.CreateUnbounded<(string, byte[])>();
        private int acknowledged;
        private int rejected;

        public List<OutgoingMessage> DeadLettered { get; } = [];

        public int Acknowledged => Volatile.Read(ref acknowledged);

        public int Rejected => Volatile.Read(ref rejected);

        public void Deliver(string key, string payload) => deliveries.Writer.TryWrite((key, Encoding.UTF8.GetBytes(payload)));

        public ValueTask EnsureTopicExistsAsync(Topic topic, CancellationToken cancellationToken) => ValueTask.CompletedTask;

        public ValueTask SendAsync(OutgoingMessage message, CancellationToken cancellationToken)
        {
            if (!deadLettersReachable)
            {
                return ValueTask.FromException(new InvalidOperationException("Broker unreachable."));
            }

            lock (DeadLettered)
            {
                DeadLettered.Add(message);
            }

            return ValueTask.CompletedTask;
        }

        public async IAsyncEnumerable<IncomingMessage> ReceiveAsync(Subscription subscription, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await foreach (var (key, payload) in deliveries.Reader.ReadAllAsync(cancellationToken))
            {
                yield return new IncomingMessage(
                    key,
                    payload,
                    new Dictionary<string, string> { ["business"] = "kept" },
                    _ =>
                    {
                        Interlocked.Increment(ref acknowledged);
                        return ValueTask.CompletedTask;
                    },
                    _ =>
                    {
                        Interlocked.Increment(ref rejected);
                        deliveries.Writer.TryWrite((key, payload));
                        return ValueTask.CompletedTask;
                    });
            }
        }
    }

    private sealed class FailingHandler(int failuresBeforeSuccess) : IMessageHandler<string>
    {
        private int attempts;

        public int Handled => Volatile.Read(ref attempts);

        public ValueTask HandleAsync(string message, CancellationToken cancellationToken) =>
            Interlocked.Increment(ref attempts) <= failuresBeforeSuccess
                ? ValueTask.FromException(new InvalidOperationException("Position book unavailable."))
                : ValueTask.CompletedTask;
    }

    private static async Task RunUntilAsync(RedeliveringBroker broker, FailingHandler handler, FakeTimeProvider time, Func<bool> done)
    {
        await using var services = new ServiceCollection().AddSingleton<IMessageHandler<string>>(handler).BuildServiceProvider();
        using var consumer = new MessageConsumerService<string>(
            Positions,
            broker,
            MessageSerializers.Of(ConsumerTestJsonContext.Default),
            services.GetRequiredService<IServiceScopeFactory>(),
            time,
            NullLogger<MessageConsumerService<string>>.Instance);
        await consumer.StartAsync(TestContext.Current.CancellationToken);
        while (!done())
        {
            time.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(TimeSpan.FromMilliseconds(2), TestContext.Current.CancellationToken);
        }

        await consumer.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task A_message_handled_after_a_few_failures_is_acknowledged_and_never_dead_lettered()
    {
        var broker = new RedeliveringBroker();
        var handler = new FailingHandler(failuresBeforeSuccess: 3);
        broker.Deliver("trade-1", "\"trade-1\"");

        await RunUntilAsync(broker, handler, new FakeTimeProvider(), () => broker.Acknowledged == 1);

        (handler.Handled, broker.Rejected, broker.DeadLettered.Count).ShouldBe((4, 3, 0));
    }

    [Fact]
    public async Task A_message_failing_every_attempt_is_dead_lettered_with_its_origin_then_acknowledged_so_the_consumer_moves_on()
    {
        var broker = new RedeliveringBroker();
        var handler = new FailingHandler(failuresBeforeSuccess: int.MaxValue);
        broker.Deliver("trade-1", "\"trade-1\"");

        await RunUntilAsync(broker, handler, new FakeTimeProvider(), () => broker.Acknowledged == 1);

        handler.Handled.ShouldBe(MessageConsumption.MaximumHandlingAttempts);
        broker.Rejected.ShouldBe(MessageConsumption.MaximumHandlingAttempts - 1);
        var deadLetter = broker.DeadLettered.ShouldHaveSingleItem();
        (deadLetter.Topic, deadLetter.Key, Encoding.UTF8.GetString(deadLetter.Payload.Span)).ShouldBe((DeadLetters.Topic, "trade-1", "\"trade-1\""));
        deadLetter.Headers[DeadLetters.OriginalTopicHeader].ShouldBe(TradesExecuted.Name);
        deadLetter.Headers[DeadLetters.ConsumerGroupHeader].ShouldBe("positions");
        deadLetter.Headers[DeadLetters.AttemptsHeader].ShouldBe("20");
        deadLetter.Headers[DeadLetters.ReasonHeader].ShouldBe("failed 20 times: Position book unavailable.");
        deadLetter.Headers["business"].ShouldBe("kept");
        deadLetter.MessageId.ShouldBe(DeadLetters.Of(new IncomingMessage("trade-1", Encoding.UTF8.GetBytes("\"trade-1\""), new Dictionary<string, string>(), _ => default, _ => default), Positions, "any", 1).MessageId);
    }

    [Fact]
    public async Task An_unreadable_message_is_dead_lettered_at_once()
    {
        var broker = new RedeliveringBroker();
        var handler = new FailingHandler(failuresBeforeSuccess: 0);
        broker.Deliver("garbage", "{not json");

        await RunUntilAsync(broker, handler, new FakeTimeProvider(), () => broker.Acknowledged == 1);

        (handler.Handled, broker.Rejected).ShouldBe((0, 0));
        broker.DeadLettered.ShouldHaveSingleItem().Headers[DeadLetters.ReasonHeader].ShouldStartWith("unreadable: ");
    }

    [Fact]
    public async Task A_message_whose_dead_letter_cannot_be_published_is_redelivered_rather_than_lost()
    {
        var broker = new RedeliveringBroker(deadLettersReachable: false);
        var handler = new FailingHandler(failuresBeforeSuccess: int.MaxValue);
        broker.Deliver("trade-1", "\"trade-1\"");

        await RunUntilAsync(broker, handler, new FakeTimeProvider(), () => broker.Rejected > MessageConsumption.MaximumHandlingAttempts);

        broker.Acknowledged.ShouldBe(0);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    [InlineData(4, 8)]
    [InlineData(7, 60)]
    [InlineData(40, 60)]
    public void Redelivery_waits_twice_as_long_after_each_failure_up_to_a_minute(int failedAttempts, int seconds) =>
        MessageConsumption.RedeliveryDelayAfter(failedAttempts).ShouldBe(TimeSpan.FromSeconds(seconds));
}
