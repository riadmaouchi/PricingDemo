namespace AppHost;

public static class MessagingTransportResourceBuilderExtensions
{
    public static IResourceBuilder<TResource> WithMessagingTransport<TResource>(this IResourceBuilder<TResource> service, MessagingTransportResources transport)
        where TResource : IResourceWithEnvironment, IResourceWithWaitSupport
    {
        service.WithEnvironment("Messaging__Transport", transport.TransportKind);
        if (transport.Nats is { } nats)
        {
            return service.WithReference(nats).WaitFor(nats);
        }

        if (transport.EventHubs is { } eventHubs)
        {
            return service
                .WithReference(eventHubs)
                .WithEnvironment("Messaging__EventHubs__KafkaEndpoint", MessagingTransportResources.EventHubsKafkaEndpoint)
                .WaitFor(eventHubs);
        }

        if (transport.RabbitMq is { } rabbitMq)
        {
            var broker = rabbitMq.GetEndpoint("amqp");
            return service
                .WithEnvironment($"ConnectionStrings__{MessagingTransportResources.ConnectionName}", ReferenceExpression.Create($"amqp://guest:guest@{broker.Property(EndpointProperty.HostAndPort)}"))
                .WaitFor(rabbitMq);
        }

        var redpanda = transport.Redpanda ?? throw new InvalidOperationException("No messaging transport resource was configured.");
        if (transport.UsesDaprSidecars)
        {
            return service
                .WithDaprSidecar(sidecar =>
                {
                    foreach (var component in transport.DaprPubSubComponents)
                    {
                        sidecar.WithReference(component);
                    }
                })
                .WaitFor(redpanda);
        }

        var kafkaEndpoint = redpanda.GetEndpoint("kafka");
        return service
            .WithEnvironment($"ConnectionStrings__{MessagingTransportResources.ConnectionName}", ReferenceExpression.Create($"{kafkaEndpoint.Property(EndpointProperty.HostAndPort)}"))
            .WaitFor(redpanda);
    }
}
