using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Pricing.Contracts;
using Quoting.Grains;

namespace Pricing.Grains.Tests;

public sealed class MarketClockRegistrationTests
{
    [Fact]
    public void The_grains_read_the_clock_of_their_host_unless_a_market_clock_is_registered_first()
    {
        var hostClock = new TestClock(TimeSpan.Zero);
        using var host = new ServiceCollection()
            .AddSingleton<TimeProvider>(hostClock)
            .AddPricingGrainServices(new ConfigurationBuilder().Build())
            .AddQuotingGrainServices(new ConfigurationBuilder().Build())
            .BuildServiceProvider();
        var shifted = new TestClock(TimeSpan.FromDays(365));
        using var travelling = new ServiceCollection()
            .AddKeyedSingleton<TimeProvider>(MarketClock.Key, shifted)
            .AddPricingGrainServices(new ConfigurationBuilder().Build())
            .BuildServiceProvider();

        host.GetRequiredKeyedService<TimeProvider>(MarketClock.Key).ShouldBeSameAs(hostClock);
        travelling.GetRequiredKeyedService<TimeProvider>(MarketClock.Key).ShouldBeSameAs(shifted);
        travelling.GetRequiredService<TimeProvider>().ShouldNotBeSameAs(shifted);
    }
}
