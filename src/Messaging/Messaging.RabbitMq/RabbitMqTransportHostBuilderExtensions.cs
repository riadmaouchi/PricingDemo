using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;

namespace Messaging.RabbitMq;

public static class RabbitMqTransportHostBuilderExtensions
{
    public const string ConfigurationSectionName = "Messaging:RabbitMq";

    public static IHostApplicationBuilder AddRabbitMqMessageTransport(this IHostApplicationBuilder builder, string connectionName)
    {
        builder.Services.Configure<RabbitMqTransportOptions>(options =>
        {
            builder.Configuration.GetSection(ConfigurationSectionName).Bind(options);
            options.ConnectionString = builder.Configuration.GetConnectionString(connectionName) ?? options.ConnectionString;
        });
        builder.Services.AddSingleton(services => ConnectionsTo(services.GetRequiredService<IOptions<RabbitMqTransportOptions>>().Value));
        builder.Services.AddSingleton<IMessageTransport, RabbitMqMessageTransport>();
        return builder;
    }

    public static IConnectionFactory ConnectionsTo(RabbitMqTransportOptions options) =>
        new ConnectionFactory
        {
            Uri = new Uri(options.ConnectionString),
            AutomaticRecoveryEnabled = false,
            RequestedHeartbeat = options.Heartbeat,
        };
}
