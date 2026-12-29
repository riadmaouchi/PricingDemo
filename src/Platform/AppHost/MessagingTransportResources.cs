using System.Reflection;
using Aspire.Hosting.Azure;
using CommunityToolkit.Aspire.Hosting.Dapr;
using Instruments.Contracts;
using MarketData.Contracts;
using Messaging;
using PricingParameters.Contracts;
using Quoting.Contracts;

namespace AppHost;

public sealed class MessagingTransportResources
{
    public const string ConnectionName = "messaging";
    private const string RedpandaImage = "redpandadata/redpanda";
    private const string RedpandaTag = "v26.3.1";
    private const int RedpandaExternalKafkaPort = 19092;
    private const string RabbitMqImage = "rabbitmq";
    private const string RabbitMqTag = "4.4.2-management";
    private const int RabbitMqPort = 5672;
    private const int RabbitMqManagementPort = 15672;
    private const int EventHubsEmulatorKafkaPort = 19093;

    private MessagingTransportResources(
        string transportKind,
        IResourceBuilder<NatsServerResource>? nats,
        IResourceBuilder<ContainerResource>? redpanda,
        IReadOnlyList<IResourceBuilder<IDaprComponentResource>> daprPubSubComponents,
        IResourceBuilder<AzureEventHubsResource>? eventHubs = null,
        IResourceBuilder<ContainerResource>? rabbitMq = null)
    {
        TransportKind = transportKind;
        Nats = nats;
        Redpanda = redpanda;
        EventHubs = eventHubs;
        RabbitMq = rabbitMq;
        DaprPubSubComponents = daprPubSubComponents;
    }

    public string TransportKind { get; }

    public IResourceBuilder<NatsServerResource>? Nats { get; }

    public IResourceBuilder<ContainerResource>? Redpanda { get; }

    public IResourceBuilder<AzureEventHubsResource>? EventHubs { get; }

    public IResourceBuilder<ContainerResource>? RabbitMq { get; }

    public static string EventHubsKafkaEndpoint => $"localhost:{EventHubsEmulatorKafkaPort}";

    public IReadOnlyList<IResourceBuilder<IDaprComponentResource>> DaprPubSubComponents { get; }

    public bool UsesDaprSidecars => DaprPubSubComponents.Count > 0;

    public static MessagingTransportResources AddConfiguredTransport(IDistributedApplicationBuilder builder, string transportKind)
    {
        if (string.Equals(transportKind, "EventHubs", StringComparison.OrdinalIgnoreCase))
        {
            return new MessagingTransportResources("EventHubs", null, null, [], AddEventHubsEmulator(builder));
        }

        if (string.Equals(transportKind, "RabbitMq", StringComparison.OrdinalIgnoreCase))
        {
            var rabbitMq = builder.AddContainer(ConnectionName, RabbitMqImage, RabbitMqTag)
                .WithEndpoint(targetPort: RabbitMqPort, name: "amqp", scheme: "tcp")
                .WithHttpEndpoint(targetPort: RabbitMqManagementPort, name: "management");
            return new MessagingTransportResources("RabbitMq", null, null, [], rabbitMq: rabbitMq);
        }

        var usesDapr = string.Equals(transportKind, "Dapr", StringComparison.OrdinalIgnoreCase);
        if (!usesDapr && !string.Equals(transportKind, "Redpanda", StringComparison.OrdinalIgnoreCase))
        {
            return new MessagingTransportResources("Nats", builder.AddNats(ConnectionName).WithJetStream().WithDataVolume(), null, []);
        }

        var redpanda = builder.AddContainer(usesDapr ? "redpanda" : ConnectionName, RedpandaImage, RedpandaTag)
            .WithArgs(
                "redpanda", "start", "--mode", "dev-container", "--smp", "1",
                "--kafka-addr", $"internal://0.0.0.0:9092,external://0.0.0.0:{RedpandaExternalKafkaPort}",
                "--advertise-kafka-addr", $"internal://{ConnectionName}:9092,external://localhost:{RedpandaExternalKafkaPort}")
            .WithEndpoint(port: RedpandaExternalKafkaPort, targetPort: RedpandaExternalKafkaPort, name: "kafka", scheme: "tcp");
        if (!usesDapr)
        {
            return new MessagingTransportResources("Redpanda", null, redpanda, []);
        }

        builder.AddDapr();
        IResourceBuilder<IDaprComponentResource>[] components =
        [
            builder.AddDaprPubSub(ConnectionName, new DaprComponentOptions { LocalPath = "../../../deploy/dapr/messaging.yaml" }),
            builder.AddDaprPubSub("messaging-broadcast", new DaprComponentOptions { LocalPath = "../../../deploy/dapr/messaging-broadcast.yaml" }),
        ];
        return new MessagingTransportResources("Dapr", null, redpanda, components);
    }

    public static IReadOnlyList<string> PublishedTopics() =>
    [
        .. new[] { typeof(InstrumentsTopics), typeof(MarketDataTopics), typeof(PricingParametersTopics), typeof(QuotingTopics), typeof(DeadLetters) }
            .SelectMany(topics => topics.GetFields(BindingFlags.Public | BindingFlags.Static))
            .Where(field => field.FieldType == typeof(Topic))
            .Select(field => ((Topic)field.GetValue(null)!).Name)
            .Order(StringComparer.Ordinal),
    ];

    private static IResourceBuilder<AzureEventHubsResource> AddEventHubsEmulator(IDistributedApplicationBuilder builder)
    {
        var eventHubs = builder.AddAzureEventHubs(ConnectionName)
            .RunAsEmulator(emulator => emulator.WithEndpoint(port: EventHubsEmulatorKafkaPort, targetPort: 9092, name: "kafka", scheme: "tcp", isProxied: false));
        foreach (var topic in PublishedTopics())
        {
            eventHubs.AddHub(topic.Replace('.', '-'), topic);
        }

        return eventHubs;
    }
}
