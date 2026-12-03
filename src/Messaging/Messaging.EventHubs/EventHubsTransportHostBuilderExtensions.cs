using Messaging.KafkaProtocol;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace Messaging.EventHubs;

public static class EventHubsTransportHostBuilderExtensions
{
    public const string ConfigurationSectionName = "Messaging:EventHubs";

    public static IHostApplicationBuilder AddEventHubsMessageTransport(this IHostApplicationBuilder builder, string connectionName)
    {
        builder.Services.Configure<KafkaProtocolOptions>(options =>
        {
            builder.Configuration.GetSection(ConfigurationSectionName).Bind(options);
            var connectionString = builder.Configuration.GetConnectionString(connectionName)
                ?? throw new InvalidOperationException($"The Event Hubs transport needs the connection string {connectionName}.");
            EventHubsNamespace.ConnectThroughKafka(options, connectionString, builder.Configuration[$"{ConfigurationSectionName}:KafkaEndpoint"]);
        });
        builder.Services.TryAddSingleton(TimeProvider.System);
        builder.Services.AddSingleton<IMessageTransport, KafkaProtocolMessageTransport>();
        return builder;
    }
}
