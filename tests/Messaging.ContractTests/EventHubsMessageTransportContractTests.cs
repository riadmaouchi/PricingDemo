using System.Collections.Concurrent;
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

    private readonly INetwork network;
    private readonly AzuriteContainer azurite;
    private readonly EventHubsContainer container;
    private readonly ConcurrentQueue<string> unusedEventHubs = new(Enumerable.Range(1, 7).Select(number => $"contract.durable-{number}"));

    public EventHubsFixture()
    {
        network = new NetworkBuilder().Build();
        azurite = new AzuriteBuilder("mcr.microsoft.com/azure-storage/azurite:3.38.0").WithNetwork(network).WithNetworkAliases(AzuriteAlias).Build();
        var namespaceConfiguration = unusedEventHubs.Aggregate(
            EventHubsServiceConfiguration.Create(),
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

    public async ValueTask InitializeAsync() => await container.StartAsync();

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

    protected override IMessageTransport CreateTransport(string instanceId)
    {
        var options = new KafkaProtocolOptions { InstanceId = instanceId, RedeliveryDelay = TimeSpan.FromMilliseconds(100) };
        EventHubsNamespace.ConnectThroughKafka(options, fixture.ConnectionString, fixture.KafkaEndpoint);
        return new KafkaProtocolMessageTransport(Options.Create(options), TestClock.Current);
    }
}
