using System.Runtime.CompilerServices;
using Messaging.Outbox;
using Microsoft.Extensions.Time.Testing;

namespace Messaging.Tests;

public sealed class OutboxBatchTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeTimeProvider clock = new(Now);
    private readonly List<string> postponed = [];

    private sealed class BrokerRefusing(params string[] refusedKeys) : IMessageTransport
    {
        public List<OutgoingMessage> Taken { get; } = [];

        public int Asked { get; private set; }

        public Func<Exception> Failure { get; init; } = () => new InvalidOperationException("message too large");

        public ValueTask EnsureTopicExistsAsync(Topic topic, CancellationToken cancellationToken) => ValueTask.CompletedTask;

        public ValueTask SendAsync(OutgoingMessage message, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Asked++;
            if (refusedKeys.Contains(message.Key))
            {
                throw Failure();
            }

            Taken.Add(message);
            return ValueTask.CompletedTask;
        }

        public async IAsyncEnumerable<IncomingMessage> ReceiveAsync(Subscription subscription, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await Task.CompletedTask;
            yield break;
        }
    }

    private static OutboxMessage Pending(string key) =>
        new()
        {
            Id = Guid.CreateVersion7(),
            TopicName = "instruments.option-chain-revised",
            Guarantee = DeliveryGuarantee.Durable,
            MessageKey = key,
            Payload = [1, 2],
            Headers = new Dictionary<string, string> { ["traceparent"] = key },
            OccurredAt = Now,
        };

    private Task<int> SendAsync(IMessageTransport broker, IReadOnlyList<OutboxMessage> pending, CancellationToken? cancellationToken = null) =>
        OutboxBatch.SendAsync(pending, broker, clock, (message, _) => postponed.Add(message.MessageKey), cancellationToken ?? TestContext.Current.CancellationToken);

    [Fact]
    public async Task A_message_the_broker_refuses_is_kept_for_later_and_the_others_leave()
    {
        var broker = new BrokerRefusing("BTC");
        var pending = new[] { Pending("BTC"), Pending("ETH"), Pending("SOL") };

        (await SendAsync(broker, pending)).ShouldBe(2);

        broker.Taken.Select(message => (message.Key, message.MessageId, message.Topic.Name, message.Headers["traceparent"]))
            .ShouldBe(pending.Skip(1).Select(message => (message.MessageKey, message.Id.ToString(), message.TopicName, message.MessageKey)));
        pending.Select(message => message.DispatchedAt).ShouldBe([null, Now, Now]);
        (pending[0].FailedAttempts, pending[0].NextAttemptAt).ShouldBe((1, Now.AddSeconds(1)));
        (pending[1].FailedAttempts, pending[1].NextAttemptAt).ShouldBe((0, null));
        postponed.ShouldBe(["BTC"]);
    }

    [Fact]
    public async Task Each_failure_waits_longer_up_to_a_minute_and_the_message_is_never_given_up()
    {
        var message = Pending("BTC");
        var broker = new BrokerRefusing("BTC");
        var delays = new List<double>();
        for (var attempt = 0; attempt < 30; attempt++)
        {
            await SendAsync(broker, [message]);
            delays.Add((message.NextAttemptAt!.Value - Now).TotalSeconds);
        }

        delays.Take(8).ShouldBe([1, 2, 4, 8, 16, 32, 60, 60]);
        (delays[^1], message.FailedAttempts, message.DispatchedAt).ShouldBe((60, 30, null));
    }

    [Fact]
    public async Task A_broker_that_refuses_three_messages_in_a_row_is_left_alone_until_the_next_round()
    {
        var broker = new BrokerRefusing("A", "B", "C", "D");
        var pending = new[] { Pending("A"), Pending("B"), Pending("C"), Pending("D"), Pending("ETH") };

        (await SendAsync(broker, pending)).ShouldBe(0);

        broker.Asked.ShouldBe(3);
        pending.Select(message => message.FailedAttempts).ShouldBe([1, 1, 1, 0, 0]);
    }

    [Fact]
    public async Task Failures_apart_from_one_another_do_not_stop_the_round()
    {
        var broker = new BrokerRefusing("A", "B", "C");

        (await SendAsync(broker, [Pending("A"), Pending("B"), Pending("ETH"), Pending("C"), Pending("SOL")])).ShouldBe(2);

        broker.Asked.ShouldBe(5);
    }

    [Fact]
    public async Task A_send_that_times_out_is_a_failure_and_a_service_that_stops_is_not()
    {
        var timedOut = Pending("BTC");
        await SendAsync(new BrokerRefusing("BTC") { Failure = () => new TaskCanceledException("timed out") }, [timedOut]);
        timedOut.FailedAttempts.ShouldBe(1);

        var interrupted = Pending("ETH");
        await Should.ThrowAsync<OperationCanceledException>(() => SendAsync(new BrokerRefusing(), [interrupted], new CancellationToken(canceled: true)));
        (interrupted.FailedAttempts, interrupted.DispatchedAt).ShouldBe((0, null));
    }
}
