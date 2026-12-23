namespace Quoting.Entities.Tests;

public sealed class HedgeBacktestTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 21, 9, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan EveryMinute = TimeSpan.FromMinutes(1);
    private const decimal SliceRounding = 0.000001m;

    private static SlicingSchedule Twap(HedgeSide side, decimal units, decimal? limit = null, SlicingStrategy strategy = SlicingStrategy.Twap) =>
        new(strategy, side, units, Start, Start.AddMinutes(10), limit, 0m, null);

    private static IReadOnlyList<MarketSample> Minutes(Func<int, decimal> priceAtMinute) =>
        [.. Enumerable.Range(0, 11).Select(minute => new MarketSample(Start.AddMinutes(minute), priceAtMinute(minute), 0m))];

    [Fact]
    public void A_twap_on_a_flat_market_fills_everything_at_the_market_with_no_slippage()
    {
        IReadOnlyList<MarketSample> market = [new(Start.AddMinutes(-1), 90m, 0m), .. Minutes(_ => 100m), new(Start.AddMinutes(10).AddTicks(1), 200m, 0m)];

        var report = HedgeBacktest.Run(Twap(HedgeSide.Sell, 10m), market, EveryMinute);

        report.State.ShouldBe(HedgeOrderState.Done);
        (report.Filled, report.AveragePrice, report.ArrivalPrice, report.PeriodTimeWeightedPrice).ShouldBe((10m, 100m, 100m, 100m));
        (report.SlippageAgainstArrival, report.SlippageAgainstTimeWeightedPrice, report.SlippageAgainstVolumeWeightedPrice).ShouldBe((0m, 0m, null));
        report.Remaining[^1].Units.ShouldBe(0m);
    }

    [Fact]
    public void A_twap_buying_into_a_rising_market_pays_the_rise_against_its_arrival_but_little_against_the_period()
    {
        var report = HedgeBacktest.Run(Twap(HedgeSide.Buy, 10m), Minutes(minute => 100m + minute), EveryMinute);

        (report.Filled, report.ArrivalPrice, report.PeriodTimeWeightedPrice).ShouldBe((10m, 100m, 105m));
        report.AveragePrice!.Value.ShouldBe(105.5m, SliceRounding);
        report.SlippageAgainstArrival!.Value.ShouldBe(550m, 0.001m);
        report.SlippageAgainstTimeWeightedPrice!.Value.ShouldBe(47.619m, 0.001m);
        report.Remaining.Select(point => decimal.Round(point.Units, 6)).ShouldBe([10m, 9m, 8m, 7m, 6m, 5m, 4m, 3m, 2m, 1m, 0m]);
    }

    [Fact]
    public void A_limit_stops_the_fills_where_the_market_crosses_it_and_the_rest_expires_after_the_closing_window()
    {
        var report = HedgeBacktest.Run(Twap(HedgeSide.Buy, 10m, limit: 104m), Minutes(minute => 100m + minute), EveryMinute);

        report.State.ShouldBe(HedgeOrderState.Expired);
        report.Filled.ShouldBe(4m, SliceRounding);
        report.AveragePrice!.Value.ShouldBe(102.5m, SliceRounding);
        report.Remaining[^1].At.ShouldBe(Start.AddMinutes(12));
        report.Remaining[^1].Units.ShouldBe(6m, SliceRounding);
    }

    [Fact]
    public void A_backtest_meets_the_refusals_of_a_live_order_and_needs_a_slice_interval()
    {
        HedgeBacktest.Run(Twap(HedgeSide.Buy, 1m, strategy: SlicingStrategy.Pov) with { ParticipationRate = 0.1m }, Minutes(_ => 100m), EveryMinute).Refusal.ShouldBe(HedgeOrderRefusal.VolumeNotAvailable);
        HedgeBacktest.Run(Twap(HedgeSide.Buy, 0m), Minutes(_ => 100m), EveryMinute).ShouldSatisfyAllConditions(
            report => report.Refusal.ShouldBe(HedgeOrderRefusal.NothingToHedge),
            report => report.Remaining.ShouldBeEmpty());
        Should.Throw<ArgumentOutOfRangeException>(() => HedgeBacktest.Run(Twap(HedgeSide.Buy, 1m), Minutes(_ => 100m), TimeSpan.Zero));
    }

    [Fact]
    public void A_market_that_opens_after_the_start_has_no_arrival_and_fills_once_it_quotes()
    {
        var lateMarket = Minutes(_ => 100m).Where(sample => sample.At >= Start.AddMinutes(3)).Reverse().ToList();

        var report = HedgeBacktest.Run(Twap(HedgeSide.Buy, 10m), lateMarket, EveryMinute);

        report.ArrivalPrice.ShouldBeNull();
        report.SlippageAgainstArrival.ShouldBeNull();
        (report.Filled, report.AveragePrice, report.State).ShouldBe((10m, 100m, HedgeOrderState.Done));
        report.Remaining.Take(3).Select(point => point.Units).ShouldBe([10m, 10m, 10m]);
    }
}
