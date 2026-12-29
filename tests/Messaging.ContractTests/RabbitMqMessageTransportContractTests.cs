using System.Collections.Concurrent;
using System.Text;
using Messaging.RabbitMq;
using Microsoft.Extensions.Options;
using Testcontainers.RabbitMq;

namespace Messaging.ContractTests;

public sealed class RabbitMqFixture : IAsyncLifetime
{
    private readonly RabbitMqContainer container = new RabbitMqBuilder("rabbitmq:4.4.2").Build();

    public string ConnectionString => container.GetConnectionString();

    public async ValueTask InitializeAsync() => await container.StartAsync();

    public async ValueTask DisposeAsync() => await container.DisposeAsync();
}

public sealed class RabbitMqMessageTransportContractTests(RabbitMqFixture fixture) : MessageTransportContract, IClassFixture<RabbitMqFixture>
{
    protected override IMessageTransport CreateTransport(string instanceId)
    {
        var options = new RabbitMqTransportOptions { ConnectionString = fixture.ConnectionString };
        return new RabbitMqMessageTransport(RabbitMqTransportHostBuilderExtensions.ConnectionsTo(options), Options.Create(options));
    }

    [Fact]
    public async Task Each_new_group_reads_the_whole_history_once_and_then_only_what_follows()
    {
        const int published = 20;
        var topic = NewDurableTopic();
        var transport = Transport("history");
        foreach (var number in Enumerable.Range(0, published))
        {
            await transport.SendAsync(NumberedMessage(topic, number), TestContext.Current.CancellationToken);
        }

        var booking = await ReadAsync(transport, new Subscription(topic, "booking", ConsumptionMode.Competing), published);
        var archive = await ReadAsync(transport, new Subscription(topic, "archive", ConsumptionMode.Competing), published);
        await transport.SendAsync(NumberedMessage(topic, published), TestContext.Current.CancellationToken);
        var bookingAfterwards = await ReadAsync(transport, new Subscription(topic, "booking", ConsumptionMode.Competing), 1);

        var expected = Enumerable.Range(0, published).Select(number => $"trade-{number}").ToArray();
        booking.ShouldBe(expected);
        archive.ShouldBe(expected);
        bookingAfterwards.ShouldBe([$"trade-{published}"]);
    }

    private static OutgoingMessage NumberedMessage(Topic topic, int number) =>
        new(topic, "BTC", Guid.NewGuid().ToString(), Encoding.UTF8.GetBytes($"trade-{number}"), new Dictionary<string, string>());

    private async Task<string[]> ReadAsync(IMessageTransport transport, Subscription subscription, int count)
    {
        var read = new ConcurrentQueue<string>();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(DeliveryTimeout);
        await foreach (var incoming in transport.ReceiveAsync(subscription, timeout.Token))
        {
            read.Enqueue(Encoding.UTF8.GetString(incoming.Payload.Span));
            await incoming.AcknowledgeAsync(timeout.Token);
            if (read.Count == count)
            {
                break;
            }
        }

        return [.. read];
    }
}
