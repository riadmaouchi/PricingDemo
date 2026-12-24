using Quoting.Contracts;

namespace Pricing.Grains.Tests;

[Collection(PricingClusterCollection.Name)]
public sealed class HedgeBacktestGrainTests(PricingClusterFixture fixture)
{
    private static readonly DateTimeOffset Start = new(2026, 12, 21, 9, 0, 0, TimeSpan.Zero);

    private static HedgeBacktestTerms TwapOf(string underlying, decimal units, TimeSpan sliceInterval) =>
        new(underlying, "Buy", units, "Twap", Start, Start.AddMinutes(10), null, sliceInterval);

    [Fact]
    public async Task A_twap_replayed_on_the_recorded_spot_fills_at_the_market_with_no_slippage_on_a_flat_market()
    {
        var backtest = await fixture.Cluster.GrainFactory.GetGrain<IHedgeBacktestGrain>(0).RunAsync(TwapOf(" recordedcoin ", 10m, TimeSpan.FromMinutes(1)));

        (backtest.Refusal, backtest.State, backtest.Filled).ShouldBe((null, "Done", 10m));
        (backtest.AveragePrice, backtest.ArrivalPrice, backtest.PeriodTimeWeightedPrice).ShouldBe((RecordedMarketForTests.RecordedTimeWeightedPrice, RecordedMarketForTests.RecordedTimeWeightedPrice, RecordedMarketForTests.RecordedTimeWeightedPrice));
        (backtest.SlippageAgainstArrival, backtest.SlippageAgainstTimeWeightedPrice).ShouldBe((0m, 0m));
        backtest.MarketSamples.ShouldBe(24);
        backtest.Remaining[^1].Units.ShouldBe(0m);
    }

    [Fact]
    public async Task A_pov_replayed_on_the_recorded_volume_takes_its_share_and_is_compared_with_the_volume_weighted_price()
    {
        var terms = TwapOf(RecordedMarketForTests.RecordedUnderlying, 10m, TimeSpan.FromMinutes(1)) with { Strategy = "Pov", ParticipationRate = 0.1m };

        var backtest = await fixture.Cluster.GrainFactory.GetGrain<IHedgeBacktestGrain>(0).RunAsync(terms);

        (backtest.Refusal, backtest.State, backtest.Filled, backtest.PeriodTradedVolume).ShouldBe((null, "Expired", 4m, 40m));
        backtest.PeriodVolumeWeightedPrice.ShouldBe(RecordedMarketForTests.RecordedVolumeWeightedPrice);
        backtest.SlippageAgainstVolumeWeightedPrice!.Value.ShouldBe(25.204m, 0.001m);
        (await fixture.Cluster.GrainFactory.GetGrain<IHedgeBacktestGrain>(0).RunAsync(terms with { ParticipationRate = 0m })).Refusal.ShouldBe("ParticipationRateOutOfRange");
    }

    [Fact]
    public async Task A_backtest_says_when_the_market_was_not_recorded_and_meets_the_refusals_of_a_live_order()
    {
        var grain = fixture.Cluster.GrainFactory.GetGrain<IHedgeBacktestGrain>(0);

        (await grain.RunAsync(TwapOf(RecordedMarketForTests.UnreachableUnderlying, 1m, TimeSpan.FromMinutes(1)))).Refusal.ShouldBe("MarketNotRecorded");
        (await grain.RunAsync(TwapOf(RecordedMarketForTests.RecordedUnderlying, 1m, TimeSpan.FromMinutes(1)) with { EndsAt = Start.AddDays(40) })).Refusal.ShouldBe("MarketNotRecorded");
        (await grain.RunAsync(TwapOf(RecordedMarketForTests.RecordedUnderlying, 0m, TimeSpan.FromMinutes(1)))).Refusal.ShouldBe("NothingToHedge");
        await Should.ThrowAsync<ArgumentException>(() => grain.RunAsync(TwapOf(RecordedMarketForTests.RecordedUnderlying, 1m, TimeSpan.FromMilliseconds(500))));
        await Should.ThrowAsync<ArgumentException>(() => grain.RunAsync(TwapOf(RecordedMarketForTests.RecordedUnderlying, 1m, TimeSpan.FromMinutes(1)) with { Side = "buy" }));
        await Should.ThrowAsync<ArgumentException>(() => grain.RunAsync(TwapOf(RecordedMarketForTests.RecordedUnderlying, 1m, TimeSpan.FromMinutes(1)) with { Strategy = "twap" }));
    }
}
