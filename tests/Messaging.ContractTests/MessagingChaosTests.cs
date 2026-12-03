using System.Collections.Concurrent;
using System.Text.Json.Serialization;
using Messaging.Nats;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NATS.Client.Core;
using Testcontainers.Nats;

namespace Messaging.ContractTests;

public sealed class MessagingChaosTests : IAsyncLifetime
{
    private static readonly Topic PriceEvents = new("chaos.price-events", DeliveryGuarantee.Durable);

    private readonly NatsContainer nats = new NatsBuilder("nats:2.15.3").WithCommand("--jetstream").Build();
    private NatsConnection? connection;

    public async ValueTask InitializeAsync()
    {
        await nats.StartAsync();
        connection = new NatsConnection(new NatsOpts { Url = nats.GetConnectionString(), MaxReconnectRetry = -1 });
        await connection.ConnectAsync();
    }

    public async ValueTask DisposeAsync()
    {
        if (connection is not null)
        {
            await connection.DisposeAsync();
        }

        await nats.DisposeAsync();
    }

    [Fact]
    public async Task Consumer_keeps_handling_messages_after_the_broker_was_frozen_and_loses_none_published_before()
    {
        var transport = new NatsMessageTransport(connection!, Options.Create(new NatsTransportOptions { RedeliveryDelay = TimeSpan.FromMilliseconds(100) }));
        var handled = new ConcurrentDictionary<string, int>();
        var publisher = new MessagePublisher(transport, MessageSerializers.Of(MessagingChaosJsonContext.Default));
        using var services = new ServiceCollection().AddScoped<IMessageHandler<string>>(_ => new RecordingHandler(handled)).BuildServiceProvider();
        var consumer = new MessageConsumerService<string>(
            new Subscription(PriceEvents, "chaos-consumer", ConsumptionMode.Competing),
            transport,
            MessageSerializers.Of(MessagingChaosJsonContext.Default),
            services.GetRequiredService<IServiceScopeFactory>(),
            TimeProvider.System,
            NullLogger<MessageConsumerService<string>>.Instance);
        await consumer.StartAsync(TestContext.Current.CancellationToken);
        await publisher.PublishAsync(PriceEvents, "before", "before-outage", TestContext.Current.CancellationToken);
        await WaitUntilAsync(() => handled.ContainsKey("before-outage"));

        await nats.PauseAsync(TestContext.Current.CancellationToken);
        await Task.Delay(TimeSpan.FromSeconds(8), TestContext.Current.CancellationToken);
        await nats.UnpauseAsync(TestContext.Current.CancellationToken);
        await PublishWithRetriesAsync(publisher, "after-outage");

        await WaitUntilAsync(() => handled.ContainsKey("after-outage"));
        await consumer.StopAsync(TestContext.Current.CancellationToken);
        handled["before-outage"].ShouldBe(1);
    }

    private static async Task PublishWithRetriesAsync(MessagePublisher publisher, string message)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                await publisher.PublishAsync(PriceEvents, message, message, TestContext.Current.CancellationToken);
                return;
            }
            catch (Exception) when (attempt < 30)
            {
                await Task.Delay(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);
            }
        }
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(60));
        while (!condition())
        {
            await Task.Delay(TimeSpan.FromMilliseconds(100), timeout.Token);
        }
    }

    private sealed class RecordingHandler(ConcurrentDictionary<string, int> handled) : IMessageHandler<string>
    {
        public ValueTask HandleAsync(string message, CancellationToken cancellationToken)
        {
            handled.AddOrUpdate(message, 1, (_, count) => count + 1);
            return ValueTask.CompletedTask;
        }
    }
}

[JsonSerializable(typeof(string))]
internal sealed partial class MessagingChaosJsonContext : JsonSerializerContext;
