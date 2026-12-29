using System.Collections.Concurrent;
using Confluent.Kafka;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Networks;
using Messaging.EventHubs;
using Messaging.KafkaProtocol;
using Microsoft.Extensions.Options;
using Testcontainers.Azurite;
using Testcontainers.EventHubs;

namespace Messaging.ContractTests;

public sealed class EventHubsFixture : IAsyncLifetime
{
    private const int KafkaPort = 9092;
    private const string AzuriteAlias = "azurite";
    private const string ReadinessEventHub = "contract.readiness";

    private static readonly TimeSpan ReadinessTimeout = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan ReadinessAttempt = TimeSpan.FromSeconds(15);

    private readonly INetwork network;
    private readonly AzuriteContainer azurite;
    private readonly EventHubsContainer container;
    private readonly ConcurrentQueue<string> unusedEventHubs = new(Enumerable.Range(1, 7).Select(number => $"contract.durable-{number}"));

    public EventHubsFixture()
    {
        network = new NetworkBuilder().Build();
        azurite = new AzuriteBuilder("mcr.microsoft.com/azure-storage/azurite:3.38.0").WithNetwork(network).WithNetworkAliases(AzuriteAlias).Build();
        var namespaceConfiguration = unusedEventHubs.Aggregate(
            EventHubsServiceConfiguration.Create().WithEntity(ReadinessEventHub, 1),
            (configuration, eventHub) => configuration.WithEntity(eventHub, 3));
        container = new EventHubsBuilder("mcr.microsoft.com/azure-messaging/eventhubs-emulator:2.2.1")
            .WithAcceptLicenseAgreement(true)
            .WithConfigurationBuilder(namespaceConfiguration)
            .WithAzuriteContainer(network, azurite, AzuriteAlias)
            .WithPortBinding(KafkaPort, true)
            .Build();
    }

    public string ConnectionString => container.GetConnectionString();

    public string KafkaEndpoint => $"{container.Hostname}:{container.GetMappedPublicPort(KafkaPort)}";

    public string NextUnusedEventHub() =>
        unusedEventHubs.TryDequeue(out var eventHub) ? eventHub : throw new InvalidOperationException("Every declared event hub is already used by a contract test.");

    public async ValueTask InitializeAsync()
    {
        await container.StartAsync();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(ReadinessTimeout);
        while (!await DeliversAsync(timeout.Token))
        {
            await Task.Delay(TimeSpan.FromMilliseconds(500), timeout.Token);
        }
    }

    public KafkaProtocolMessageTransport ConnectAs(string instanceId)
    {
        var options = new KafkaProtocolOptions { InstanceId = instanceId, RedeliveryDelay = TimeSpan.FromMilliseconds(100) };
        EventHubsNamespace.ConnectThroughKafka(options, ConnectionString, KafkaEndpoint);
        return new KafkaProtocolMessageTransport(Options.Create(options), TestClock.Current, new TestOutputLogger<KafkaProtocolMessageTransport>());
    }

    private async Task<bool> DeliversAsync(CancellationToken cancellationToken)
    {
        using var attempt = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        attempt.CancelAfter(ReadinessAttempt);
        var topic = new Topic(ReadinessEventHub, DeliveryGuarantee.Durable);
        try
        {
            using var transport = ConnectAs("readiness");
            await transport.SendAsync(new OutgoingMessage(topic, "ready", Guid.NewGuid().ToString(), ReadOnlyMemory<byte>.Empty, new Dictionary<string, string>()), attempt.Token);
            await foreach (var _ in transport.ReceiveAsync(new Subscription(topic, $"readiness-{Guid.NewGuid():N}", ConsumptionMode.Competing), attempt.Token))
            {
                return true;
            }

            return false;
        }
        catch (Exception exception) when (exception is KafkaException or OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }

    public async ValueTask DisposeAsync()
    {
        await container.DisposeAsync();
        await azurite.DisposeAsync();
        await network.DisposeAsync();
    }
}

public sealed class EventHubsMessageTransportContractTests(EventHubsFixture fixture) : MessageTransportContract, IClassFixture<EventHubsFixture>
{
    protected override TimeSpan DeliveryTimeout => TimeSpan.FromMinutes(2);

    protected override Topic NewDurableTopic() => new(fixture.NextUnusedEventHub(), DeliveryGuarantee.Durable);

    protected override Topic NewLatestValueTopic() => new(fixture.NextUnusedEventHub(), DeliveryGuarantee.LatestValueOnly);

    protected override IMessageTransport CreateTransport(string instanceId) => fixture.ConnectAs(instanceId);
}
