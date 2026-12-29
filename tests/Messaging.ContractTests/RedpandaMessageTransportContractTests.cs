using System.Text;
using Messaging.KafkaProtocol;
using Microsoft.Extensions.Options;
using Testcontainers.Redpanda;

namespace Messaging.ContractTests;

public sealed class RedpandaFixture : IAsyncLifetime
{
    private readonly RedpandaContainer container = new RedpandaBuilder("redpandadata/redpanda:v26.3.1").Build();

    public string BootstrapServers => container.GetBootstrapAddress();

    public async ValueTask InitializeAsync() => await container.StartAsync();

    public async ValueTask DisposeAsync() => await container.DisposeAsync();
}

public sealed class RedpandaMessageTransportContractTests(RedpandaFixture fixture) : MessageTransportContract, IClassFixture<RedpandaFixture>
{
    protected override IMessageTransport CreateTransport(string instanceId) =>
        new KafkaProtocolMessageTransport(Options.Create(new KafkaProtocolOptions
        {
            BootstrapServers = fixture.BootstrapServers,
            InstanceId = instanceId,
            PartitionCount = 3,
            RedeliveryDelay = TimeSpan.FromMilliseconds(100),
        }), TestClock.Current, new TestOutputLogger<KafkaProtocolMessageTransport>());

    [Fact]
    public async Task A_group_that_starts_on_a_latest_value_topic_never_reads_the_values_already_replaced()
    {
        var topic = NewLatestValueTopic();
        var publisher = Transport("publisher");
        await publisher.EnsureTopicExistsAsync(topic, TestContext.Current.CancellationToken);
        await publisher.SendAsync(TickOf(topic, "replaced"), TestContext.Current.CancellationToken);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(DeliveryTimeout);
        var firstRead = FirstPayloadReadAsync(Transport("engine"), topic, timeout.Token);

        while (!firstRead.IsCompleted)
        {
            await publisher.SendAsync(TickOf(topic, "current"), timeout.Token);
            await Task.Delay(TimeSpan.FromMilliseconds(250), timeout.Token);
        }

        (await firstRead).ShouldBe("current");
    }

    private static async Task<string?> FirstPayloadReadAsync(IMessageTransport transport, Topic topic, CancellationToken cancellationToken)
    {
        await foreach (var incoming in transport.ReceiveAsync(new Subscription(topic, "contract-latest", ConsumptionMode.Competing), cancellationToken))
        {
            return Encoding.UTF8.GetString(incoming.Payload.Span);
        }

        return null;
    }

    private static OutgoingMessage TickOf(Topic topic, string payload) =>
        new(topic, "BTC", Guid.NewGuid().ToString(), Encoding.UTF8.GetBytes(payload), new Dictionary<string, string>());
}
