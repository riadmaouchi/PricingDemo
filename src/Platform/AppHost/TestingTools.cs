namespace AppHost;

public static class TestingTools
{
    public const string Switch = "Tools:Testing";
    private const string RedpandaConsoleImage = "redpandadata/console";
    private const string RedpandaConsoleTag = "v3.15.0";
    private const string NatsConsoleImage = "ghcr.io/nats-nui/nui";
    private const string NatsConsoleTag = "0.11.0";

    public static bool AreAskedFor(IDistributedApplicationBuilder builder) =>
        bool.TryParse(builder.Configuration[Switch], out var asked) && asked;

    public static void AddTestingTools(
        IDistributedApplicationBuilder builder,
        IEnumerable<IResourceBuilder<RedisResource>> valkeys,
        MessagingTransportResources transport)
    {
        if (!AreAskedFor(builder))
        {
            return;
        }

        foreach (var valkey in valkeys)
        {
            valkey.WithRedisInsight();
        }

        if (transport.Redpanda is { } redpanda)
        {
            builder.AddContainer("redpanda-console", RedpandaConsoleImage, RedpandaConsoleTag)
                .WithEnvironment("KAFKA_BROKERS", $"{redpanda.Resource.Name}:9092")
                .WithHttpEndpoint(targetPort: 8080, name: "http")
                .WithParentRelationship(redpanda)
                .WaitFor(redpanda);
        }

        if (transport.Nats is { } nats)
        {
            builder.AddContainer("nats-console", NatsConsoleImage, NatsConsoleTag)
                .WithHttpEndpoint(targetPort: 31311, name: "http")
                .WithParentRelationship(nats)
                .WaitFor(nats);
        }
    }
}
