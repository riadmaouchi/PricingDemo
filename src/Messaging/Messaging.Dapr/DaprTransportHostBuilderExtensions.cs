using Dapr.Client;
using Dapr.Messaging.PublishSubscribe.Extensions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Messaging.Dapr;

public static class DaprTransportHostBuilderExtensions
{
    public static IHostApplicationBuilder AddDaprMessageTransport(this IHostApplicationBuilder builder)
    {
        builder.Services.Configure<DaprTransportOptions>(builder.Configuration.GetSection("Messaging:Dapr"));
        builder.Services.AddSingleton(_ => new DaprClientBuilder().Build());
        builder.Services.AddDaprPubSubClient();
        builder.Services.AddSingleton<IMessageTransport, DaprMessageTransport>();
        return builder;
    }
}
