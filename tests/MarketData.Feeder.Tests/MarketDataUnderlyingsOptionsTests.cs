using MarketData.Adapters;

namespace MarketData.Feeder.Tests;

public sealed class MarketDataUnderlyingsOptionsTests
{
    [Fact]
    public void Every_live_venue_runs_when_no_source_is_configured()
    {
        MarketDataUnderlyingsOptions.SourcesToRun(null).ShouldBe(MarketDataUnderlyingsOptions.DefaultSources);
        MarketDataUnderlyingsOptions.SourcesToRun([]).ShouldBe(MarketDataUnderlyingsOptions.DefaultSources);
    }

    [Fact]
    public void The_configured_live_venues_run_as_configured()
    {
        MarketDataUnderlyingsOptions.SourcesToRun(["Deribit", "Okx"]).ShouldBe(["Deribit", "Okx"]);
    }

    [Theory]
    [InlineData("Simulated")]
    [InlineData("simulated")]
    public void A_simulated_market_is_never_mixed_with_live_venues(string simulated)
    {
        MarketDataUnderlyingsOptions.SourcesToRun([simulated, "Binance", "Bybit", "Okx"]).ShouldBe(["Simulated"]);
    }
}
