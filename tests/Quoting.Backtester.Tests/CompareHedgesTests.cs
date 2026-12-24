using NSubstitute;
using Quoting.Entities;
using Quoting.UseCases;

namespace Quoting.Backtester.Tests;

public sealed class CompareHedgesTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 21, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset End = Start.AddMinutes(10);
    private static readonly IReadOnlyList<MarketSample> RisingMarket = [.. Enumerable.Range(-1, 13).Select(minute => new MarketSample(Start.AddMinutes(minute), 100m + minute, 0m))];
    private static readonly IReadOnlyList<MarketSample> TradedMinutes = [.. Enumerable.Range(-1, 11).Select(minute => new MarketSample(Start.AddMinutes(minute), 100m + minute, 5m))];

    private static HedgeToCompare Hedge(params HedgeSetting[] settings) => new("BTC", HedgeSide.Buy, 10m, Start, End, TimeSpan.FromMinutes(1), null, settings);

    private static IRecordedMarket Recorded(IReadOnlyList<MarketSample>? market, IReadOnlyList<MarketSample>? traded = null, VolumeProfile? profile = null)
    {
        var recorded = Substitute.For<IRecordedMarket>();
        recorded.SpotSamplesAsync("BTC", Start.AddMinutes(-1), End.AddMinutes(1), Arg.Any<CancellationToken>()).Returns(market);
        recorded.TradedSecondsAsync("BTC", Start.AddMinutes(-1), End, Arg.Any<CancellationToken>()).Returns(traded);
        recorded.VolumeProfileAsync("BTC", Start, End, Arg.Any<CancellationToken>()).Returns(profile);
        return recorded;
    }

    private static Task<HedgeComparison?> CompareAsync(IRecordedMarket recorded, HedgeToCompare hedge) =>
        new CompareHedges(recorded).RunAsync(hedge, TestContext.Current.CancellationToken);

    [Fact]
    public async Task Each_setting_is_replayed_on_the_same_market_read_once()
    {
        var recorded = Recorded(RisingMarket, TradedMinutes, new VolumeProfile([3m, 1m]));

        var comparison = (await CompareAsync(recorded, Hedge(new(SlicingStrategy.Twap), new(SlicingStrategy.Vwap), new(SlicingStrategy.Pov, 0.1m)))).ShouldNotBeNull();

        comparison.MarketSamples.ShouldBe(13);
        comparison.Hedges.Select(hedge => (hedge.Setting.Strategy, hedge.FollowsVolumeProfile, hedge.Report.State)).ShouldBe([
            (SlicingStrategy.Twap, false, HedgeOrderState.Done),
            (SlicingStrategy.Vwap, true, HedgeOrderState.Done),
            (SlicingStrategy.Pov, false, HedgeOrderState.Expired),
        ]);
        comparison.Hedges[1].Report.AveragePrice.ShouldNotBeNull().ShouldBeLessThan(comparison.Hedges[0].Report.AveragePrice.ShouldNotBeNull());
        comparison.Hedges[2].Report.Filled.ShouldBe(5m);
        recorded.ReceivedCalls().Count().ShouldBe(3);
    }

    [Fact]
    public async Task A_vwap_without_a_recorded_profile_is_a_twap_and_says_so()
    {
        var comparison = (await CompareAsync(Recorded(RisingMarket), Hedge(new(SlicingStrategy.Twap), new(SlicingStrategy.Vwap)))).ShouldNotBeNull();

        comparison.Hedges[1].FollowsVolumeProfile.ShouldBeFalse();
        comparison.Hedges[1].Report.AveragePrice.ShouldBe(comparison.Hedges[0].Report.AveragePrice);
    }

    [Fact]
    public async Task The_volume_profile_is_read_only_for_a_vwap()
    {
        var recorded = Recorded(RisingMarket);

        await CompareAsync(recorded, Hedge(new HedgeSetting(SlicingStrategy.Twap)));

        await recorded.DidNotReceiveWithAnyArgs().VolumeProfileAsync(default!, default, default, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task A_history_that_does_not_answer_is_told_apart_from_a_period_it_did_not_record()
    {
        (await CompareAsync(Recorded(null), Hedge(new HedgeSetting(SlicingStrategy.Twap)))).ShouldBeNull();

        var unrecorded = (await CompareAsync(Recorded([]), Hedge(new HedgeSetting(SlicingStrategy.Twap)))).ShouldNotBeNull();
        (unrecorded.MarketSamples, unrecorded.Hedges.Count).ShouldBe((0, 0));
    }
}
