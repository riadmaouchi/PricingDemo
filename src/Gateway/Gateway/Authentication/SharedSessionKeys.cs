using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.DataProtection.StackExchangeRedis;
using StackExchange.Redis;

namespace Gateway.Authentication;

public static class SharedSessionKeys
{
    private const string ApplicationName = "pricing-gateway";
    private const string KeyRingName = "pricing-gateway:data-protection-keys";

    public static void ShareSessionKeysAcrossGatewayInstances(this IHostApplicationBuilder builder,
        string redisConnectionName)
    {
        _ = builder.Services.AddDataProtection().SetApplicationName(ApplicationName);
        if (!string.IsNullOrWhiteSpace(builder.Configuration.GetConnectionString(redisConnectionName)))
        {
            builder.Services.AddOptions<KeyManagementOptions>()
                .Configure<IServiceProvider>((options, services) =>
                    options.XmlRepository = new RedisXmlRepository(
                        () => services.GetRequiredKeyedService<IConnectionMultiplexer>(redisConnectionName).GetDatabase(),
                        KeyRingName));
        }
    }
}
