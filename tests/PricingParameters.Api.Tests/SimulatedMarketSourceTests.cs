using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using PricingParameters.Adapters;
using PricingParameters.Adapters.MarketSources;
using PricingParameters.UseCases;

namespace PricingParameters.Api.Tests;

public sealed class SimulatedMarketSourceTests
{
    private sealed class FixedTime : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 12, 19, 9, 0, 0, TimeSpan.Zero);
    }

    [Fact]
    public async Task The_simulated_market_gives_the_volatility_of_each_simulated_spot_and_a_fixed_rate()
    {
        var options = Options.Create(new SimulatedMarketSourceOptions { Enabled = true });

        (await new SimulatedVolatilityIndexSource(options).FindCurrentImpliedVolatilityAsync("BTC", TestContext.Current.CancellationToken)).ShouldBe(0.55);
        (await new SimulatedVolatilityIndexSource(options).FindCurrentImpliedVolatilityAsync("ETH", TestContext.Current.CancellationToken)).ShouldBe(0.7);
        (await new SimulatedVolatilityIndexSource(options).FindCurrentImpliedVolatilityAsync("SPX", TestContext.Current.CancellationToken)).ShouldBe(0.16);
        (await new SimulatedVolatilityIndexSource(options).FindCurrentImpliedVolatilityAsync("SOL", TestContext.Current.CancellationToken)).ShouldBeNull();
        (await new SimulatedRiskFreeRateSource(options).FindCurrentRiskFreeRateAsync(TestContext.Current.CancellationToken)).ShouldBe(0.04);

        var configured = Options.Create(new SimulatedMarketSourceOptions { RiskFreeRate = 0.05, Volatilities = new() { ["SOL"] = 0.9 } });
        (await new SimulatedVolatilityIndexSource(configured).FindCurrentImpliedVolatilityAsync("SOL", TestContext.Current.CancellationToken)).ShouldBe(0.9);
        (await new SimulatedVolatilityIndexSource(configured).FindCurrentImpliedVolatilityAsync("BTC", TestContext.Current.CancellationToken)).ShouldBeNull();
        (await new SimulatedRiskFreeRateSource(configured).FindCurrentRiskFreeRateAsync(TestContext.Current.CancellationToken)).ShouldBe(0.05);
    }

    [Theory]
    [InlineData("true", typeof(SimulatedVolatilityIndexSource), typeof(SimulatedRiskFreeRateSource))]
    [InlineData("false", typeof(ImpliedOrRealizedVolatilitySource), typeof(FredTreasuryBillRateSource))]
    [InlineData(null, typeof(ImpliedOrRealizedVolatilitySource), typeof(FredTreasuryBillRateSource))]
    public void The_simulated_market_replaces_deribit_binance_and_fred_when_it_is_switched_on(string? simulated, Type volatility, Type rate)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            [$"{SimulatedMarketSourceOptions.SectionName}:Enabled"] = simulated,
        }).Build();

        using var services = new ServiceCollection().AddSingleton<TimeProvider>(new FixedTime()).AddCalibrationSources(configuration).BuildServiceProvider();

        services.GetRequiredService<IImpliedVolatilityIndexSource>().ShouldBeOfType(volatility);
        services.GetRequiredService<IRiskFreeRateSource>().ShouldBeOfType(rate);
    }
}
