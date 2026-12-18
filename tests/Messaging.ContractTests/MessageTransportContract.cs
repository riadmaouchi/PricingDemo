using System.Collections.Concurrent;
using System.Text;

namespace Messaging.ContractTests;

public abstract class MessageTransportContract : IAsyncDisposable
{

    private readonly ConcurrentBag<object> transportsCreated = [];

    protected abstract IMessageTransport CreateTransport(string instanceId);

    private IMessageTransport Transport(string instanceId)
    {
        var transport = CreateTransport(instanceId);
        transportsCreated.Add(transport);
        return transport;
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var transport in transportsCreated)
        {
            switch (transport)
            {
                case IAsyncDisposable asynchronous:
                    await asynchronous.DisposeAsync();
                    break;
                case IDisposable synchronous:
                    synchronous.Dispose();
                    break;
            }
        }

        GC.SuppressFinalize(this);
    }

    protected virtual string? RedeliveryLimitation => null;

    protected virtual Topic NewDurableTopic() => new($"contract.durable-{Guid.NewGuid():N}", DeliveryGuarantee.Durable);

    protected virtual Topic NewLatestValueTopic() => new($"contract.latest-{Guid.NewGuid():N}", DeliveryGuarantee.LatestValueOnly);

    private static OutgoingMessage MessageWithKey(Topic topic, string key) =>
        new(topic, key, Guid.NewGuid().ToString(), Encoding.UTF8.GetBytes($"payload-{key}"), new Dictionary<string, string> { ["traceparent"] = "00-0af7651916cd43dd8448eb211c80319c-b7ad6b7169203331-01" });

    [Fact]
    public async Task Durable_messages_published_before_subscription_reach_a_competing_consumer_with_key_payload_and_headers()
    {
        var transport = Transport("single");
        var topic = NewDurableTopic();
        await transport.EnsureTopicExistsAsync(topic, TestContext.Current.CancellationToken);
        await transport.SendAsync(MessageWithKey(topic, "BTC"), TestContext.Current.CancellationToken);

        using var timeout = Timeout();
        await foreach (var incoming in transport.ReceiveAsync(new Subscription(topic, "contract-single", ConsumptionMode.Competing), timeout.Token))
        {
            incoming.Key.ShouldBe("BTC");
            Encoding.UTF8.GetString(incoming.Payload.Span).ShouldBe("payload-BTC");
            incoming.Headers["traceparent"].ShouldBe("00-0af7651916cd43dd8448eb211c80319c-b7ad6b7169203331-01");
            await incoming.AcknowledgeAsync(timeout.Token);
            return;
        }
    }

    [Fact]
    public async Task A_competing_consumer_keeps_up_with_a_burst_because_acknowledging_never_waits_for_the_broker()
    {
        const int burst = 300;
        var transport = Transport("burst");
        var topic = NewDurableTopic();
        await transport.EnsureTopicExistsAsync(topic, TestContext.Current.CancellationToken);
        foreach (var number in Enumerable.Range(0, burst))
        {
            await transport.SendAsync(MessageWithKey(topic, $"burst-{number}"), TestContext.Current.CancellationToken);
        }

        var received = new ConcurrentDictionary<string, int>();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await ConsumeUntilAsync(transport, new Subscription(topic, "contract-burst", ConsumptionMode.Competing), received, () => received.Count == burst, timeout);

        received.Count.ShouldBe(burst, "300 durable messages are consumed and acknowledged within 30 seconds");
    }

    [Fact]
    public async Task Competing_consumers_of_one_group_share_the_messages_and_every_message_is_delivered_at_least_once()
    {
        var topic = NewDurableTopic();
        var firstMember = Transport("member-1");
        var secondMember = Transport("member-2");
        await firstMember.EnsureTopicExistsAsync(topic, TestContext.Current.CancellationToken);
        var publishedKeys = Enumerable.Range(0, 30).Select(index => $"key-{index}").ToArray();
        foreach (var key in publishedKeys)
        {
            await firstMember.SendAsync(MessageWithKey(topic, key), TestContext.Current.CancellationToken);
        }

        var receivedKeys = new ConcurrentDictionary<string, int>();
        using var timeout = Timeout();
        var subscription = new Subscription(topic, "contract-competing", ConsumptionMode.Competing);
        var consumers = new[] { firstMember, secondMember }.Select(member => ConsumeUntilAsync(member, subscription, receivedKeys, () => receivedKeys.Count == publishedKeys.Length, timeout)).ToArray();
        await Task.WhenAll(consumers);

        receivedKeys.Keys.Order(StringComparer.Ordinal).ShouldBe(publishedKeys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Broadcast_subscribers_each_receive_messages_published_after_they_subscribed()
    {
        var topic = NewDurableTopic();
        var publisher = Transport("publisher");
        await publisher.EnsureTopicExistsAsync(topic, TestContext.Current.CancellationToken);
        var firstReceived = new ConcurrentDictionary<string, int>();
        var secondReceived = new ConcurrentDictionary<string, int>();
        using var timeout = Timeout();
        var subscription = new Subscription(topic, "contract-broadcast", ConsumptionMode.Broadcast);
        var firstSubscriber = ConsumeUntilAsync(Transport("subscriber-1"), subscription, firstReceived, () => !firstReceived.IsEmpty, timeout);
        var secondSubscriber = ConsumeUntilAsync(Transport("subscriber-2"), subscription, secondReceived, () => !secondReceived.IsEmpty, timeout);

        while (!firstSubscriber.IsCompleted || !secondSubscriber.IsCompleted)
        {
            await publisher.SendAsync(MessageWithKey(topic, "broadcast"), timeout.Token);
            await Task.Delay(TimeSpan.FromMilliseconds(250), timeout.Token);
        }

        await Task.WhenAll(firstSubscriber, secondSubscriber);
        firstReceived.ContainsKey("broadcast").ShouldBeTrue();
        secondReceived.ContainsKey("broadcast").ShouldBeTrue();
    }

    [Fact]
    public async Task Business_headers_reach_a_broadcast_subscriber_of_a_latest_value_topic_unchanged()
    {
        var topic = NewLatestValueTopic();
        var publisher = Transport("publisher");
        await publisher.EnsureTopicExistsAsync(topic, TestContext.Current.CancellationToken);
        var businessHeaders = new Dictionary<string, string>
        {
            ["traceparent"] = "00-0af7651916cd43dd8448eb211c80319c-b7ad6b7169203331-01",
            ["market-data-venue"] = "deribit",
            ["market-data-chain"] = "BTC:2026-12-25",
            ["market-data-newest-quote"] = "1796151458147",
        };
        using var timeout = Timeout();
        var giveUp = timeout.Token;
        var received = new TaskCompletionSource<IReadOnlyDictionary<string, string>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var subscriber = Task.Run(async () =>
        {
            await foreach (var incoming in Transport("subscriber-1").ReceiveAsync(new Subscription(topic, "contract-headers", ConsumptionMode.Broadcast), giveUp))
            {
                await incoming.AcknowledgeAsync(giveUp);
                received.TrySetResult(incoming.Headers);
                return;
            }
        }, giveUp);

        while (!received.Task.IsCompleted)
        {
            await publisher.SendAsync(new OutgoingMessage(topic, "BTC:2026-12-25", Guid.NewGuid().ToString(), Encoding.UTF8.GetBytes("chain"), businessHeaders), timeout.Token);
            await Task.Delay(TimeSpan.FromMilliseconds(250), timeout.Token);
        }

        var headers = await received.Task;
        await subscriber;
        foreach (var (name, value) in businessHeaders)
        {
            headers.ShouldContainKeyAndValue(name, value);
        }
    }

    [Fact]
    public async Task Durable_message_rejected_for_redelivery_is_delivered_again_as_often_as_its_consumer_rejects_it()
    {
        if (RedeliveryLimitation is { } limitation)
        {
            Assert.Skip(limitation);
        }

        var transport = Transport("redelivery");
        var topic = NewDurableTopic();
        await transport.EnsureTopicExistsAsync(topic, TestContext.Current.CancellationToken);
        await transport.SendAsync(MessageWithKey(topic, "retry-me"), TestContext.Current.CancellationToken);

        var deliveries = 0;
        using var timeout = Timeout();
        await foreach (var incoming in transport.ReceiveAsync(new Subscription(topic, "contract-redelivery", ConsumptionMode.Competing), timeout.Token))
        {
            incoming.Key.ShouldBe("retry-me");
            deliveries++;
            if (deliveries <= RejectionsBeyondAnyBrokerCap)
            {
                await incoming.RejectForRedeliveryAsync(timeout.Token);
                continue;
            }

            await incoming.AcknowledgeAsync(timeout.Token);
            break;
        }

        deliveries.ShouldBe(RejectionsBeyondAnyBrokerCap + 1);
    }

    private const int RejectionsBeyondAnyBrokerCap = 11;

    [Fact]
    public async Task Resending_a_durable_message_already_published_succeeds_and_it_is_delivered()
    {
        var transport = Transport("resend");
        var topic = NewDurableTopic();
        await transport.EnsureTopicExistsAsync(topic, TestContext.Current.CancellationToken);
        var message = MessageWithKey(topic, "sent-twice");
        await transport.SendAsync(message, TestContext.Current.CancellationToken);

        await transport.SendAsync(message, TestContext.Current.CancellationToken);

        using var timeout = Timeout();
        await foreach (var incoming in transport.ReceiveAsync(new Subscription(topic, "contract-resend", ConsumptionMode.Competing), timeout.Token))
        {
            incoming.Key.ShouldBe("sent-twice");
            await incoming.AcknowledgeAsync(timeout.Token);
            return;
        }
    }

    protected virtual TimeSpan DeliveryTimeout => TimeSpan.FromSeconds(60);

    private CancellationTokenSource Timeout()
    {
        var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(DeliveryTimeout);
        return timeout;
    }

    private static async Task ConsumeUntilAsync(
        IMessageTransport transport,
        Subscription subscription,
        ConcurrentDictionary<string, int> receivedKeys,
        Func<bool> isSatisfied,
        CancellationTokenSource timeout)
    {
        using var stopWhenSatisfied = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token);
        var watcher = StopWhenSatisfiedAsync(isSatisfied, stopWhenSatisfied, timeout.Token);
        try
        {
            await foreach (var incoming in transport.ReceiveAsync(subscription, stopWhenSatisfied.Token))
            {
                receivedKeys.AddOrUpdate(incoming.Key, 1, (_, count) => count + 1);
                await incoming.AcknowledgeAsync(stopWhenSatisfied.Token);
            }
        }
        catch (OperationCanceledException) when (!timeout.IsCancellationRequested)
        {
        }

        await watcher;
    }

    private static async Task StopWhenSatisfiedAsync(Func<bool> isSatisfied, CancellationTokenSource stopWhenSatisfied, CancellationToken timeout)
    {
        while (!isSatisfied())
        {
            await Task.Delay(TimeSpan.FromMilliseconds(50), timeout);
        }

        await stopWhenSatisfied.CancelAsync();
    }
}
