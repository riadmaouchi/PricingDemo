using Messaging.KafkaProtocol;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace Messaging.Redpanda;

public static class RedpandaTransportHostBuilderExtensions
{
    public const string ConfigurationSectionName = "Messaging:Redpanda";

    public static IHostApplicationBuilder AddRedpandaMessageTransport(this IHostApplicationBuilder builder, string connectionName)
    {
        builder.Services.Configure<KafkaProtocolOptions>(options =>
        {
            builder.Configuration.GetSection(ConfigurationSectionName).Bind(options);
            options.BootstrapServers = builder.Configuration.GetConnectionString(connectionName) ?? options.BootstrapServers;
        });
        builder.Services.TryAddSingleton(TimeProvider.System);
        builder.Services.AddSingleton<IMessageTransport, KafkaProtocolMessageTransport>();
        return builder;
    }
}
