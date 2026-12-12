using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json.Serialization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Messaging.Tests;

[JsonSerializable(typeof(string))]
public sealed partial class ConsumerTestJsonContext : JsonSerializerContext;

public sealed class MessageConsumerServiceTests
{
    private static readonly Topic TradesExecuted = new("quoting.trade-executed", DeliveryGuarantee.Durable);

    private sealed class BrokerUnreachableAtFirst(int failedProvisionings) : IMessageTransport
    {
        private int provisionings;

        public int Provisionings => Volatile.Read(ref provisionings);

        public TaskCompletionSource Acknowledged { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public ValueTask EnsureTopicExistsAsync(Topic topic, CancellationToken cancellationToken) =>
            Interlocked.Increment(ref provisionings) <= failedProvisionings
                ? ValueTask.FromException(new InvalidOperationException("Broker unreachable."))
                : ValueTask.CompletedTask;

        public ValueTask SendAsync(OutgoingMessage message, CancellationToken cancellationToken) => ValueTask.CompletedTask;

        public async IAsyncEnumerable<IncomingMessage> ReceiveAsync(Subscription subscription, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            yield return new IncomingMessage(
                "trade-1",
                Encoding.UTF8.GetBytes("\"trade-1\""),
                new Dictionary<string, string>(),
                _ =>
                {
                    Acknowledged.TrySetResult();
                    return ValueTask.CompletedTask;
                },
                _ => ValueTask.CompletedTask);
            await Task.Delay(Timeout.Infinite, cancellationToken);
        }
    }

    private sealed class AcceptingHandler : IMessageHandler<string>
    {
        public ValueTask HandleAsync(string message, CancellationToken cancellationToken) => ValueTask.CompletedTask;
    }

    [Fact]
    public async Task A_broker_unreachable_at_start_up_delays_consumption_instead_of_stopping_the_host()
    {
        var transport = new BrokerUnreachableAtFirst(failedProvisionings: 2);
        var time = new FakeTimeProvider();
        await using var services = new ServiceCollection().AddScoped<IMessageHandler<string>, AcceptingHandler>().BuildServiceProvider();
        using var consumer = new MessageConsumerService<string>(
            new Subscription(TradesExecuted, "positions", ConsumptionMode.Competing),
            transport,
            MessageSerializers.Of(ConsumerTestJsonContext.Default),
            services.GetRequiredService<IServiceScopeFactory>(),
            time,
            NullLogger<MessageConsumerService<string>>.Instance);

        await consumer.StartAsync(TestContext.Current.CancellationToken);
        while (!transport.Acknowledged.Task.IsCompleted)
        {
            time.Advance(MessageConsumption.DelayBeforeResubscribing);
            await Task.WhenAny(transport.Acknowledged.Task, Task.Delay(TimeSpan.FromMilliseconds(20), TestContext.Current.CancellationToken));
        }

        consumer.ExecuteTask.ShouldNotBeNull().IsCompleted.ShouldBeFalse();
        transport.Provisionings.ShouldBe(3);
        await consumer.StopAsync(TestContext.Current.CancellationToken);
    }
}
