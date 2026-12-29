using Messaging.Dapr;
using Messaging.EventHubs;
using Messaging.Nats;
using Messaging.RabbitMq;
using Messaging.Redpanda;
using Microsoft.Extensions.Hosting;

namespace Messaging.Transports;

public static class MessagingTransportHostBuilderExtensions
{
    public const string TransportKindConfigurationKey = "Messaging:Transport";
    public const string MessagingConnectionName = "messaging";

    public static IHostApplicationBuilder AddMessagingTransport(this IHostApplicationBuilder builder)
    {
        var configuredKind = builder.Configuration[TransportKindConfigurationKey] ?? nameof(MessagingTransportKind.Nats);
        var transportKind = Enum.Parse<MessagingTransportKind>(configuredKind, ignoreCase: true);
        _ = transportKind switch
        {
            MessagingTransportKind.Nats => builder.AddNatsMessageTransport(MessagingConnectionName),
            MessagingTransportKind.Redpanda => builder.AddRedpandaMessageTransport(MessagingConnectionName),
            MessagingTransportKind.Dapr => builder.AddDaprMessageTransport(),
            MessagingTransportKind.EventHubs => builder.AddEventHubsMessageTransport(MessagingConnectionName),
            MessagingTransportKind.RabbitMq => builder.AddRabbitMqMessageTransport(MessagingConnectionName),
            _ => throw new InvalidOperationException($"Unsupported messaging transport {configuredKind}."),
        };
        builder.Services.AddMessagePublishing();
        return builder;
    }
}
