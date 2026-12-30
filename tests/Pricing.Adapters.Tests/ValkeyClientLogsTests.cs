using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ServiceDefaults;

namespace Pricing.Adapters.Tests;

public sealed class ValkeyClientLogsTests
{
    [Fact]
    public void A_service_tells_the_failures_of_the_valkey_client_and_not_each_step_of_its_reconnections()
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { EnvironmentName = Environments.Production });
        builder.AddServiceDefaults();
        using var host = builder.Build();
        var logs = host.Services.GetRequiredService<ILoggerFactory>();

        var valkeyClient = logs.CreateLogger("StackExchange.Redis.ConnectionMultiplexer");

        valkeyClient.IsEnabled(LogLevel.Information).ShouldBeFalse();
        valkeyClient.IsEnabled(LogLevel.Warning).ShouldBeTrue();
        logs.CreateLogger("Pricing.Silo").IsEnabled(LogLevel.Information).ShouldBeTrue();
    }
}
