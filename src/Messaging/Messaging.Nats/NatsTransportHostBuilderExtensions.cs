using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Messaging.Nats;

public static class NatsTransportHostBuilderExtensions
{
    public static IHostApplicationBuilder AddNatsMessageTransport(this IHostApplicationBuilder builder, string connectionName)
    {
        builder.AddNatsClient(connectionName);
        builder.Services.Configure<NatsTransportOptions>(builder.Configuration.GetSection("Messaging:Nats"));
        builder.Services.AddSingleton<IMessageTransport, NatsMessageTransport>();
        return builder;
    }
}
