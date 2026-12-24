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

    private static SlicingSchedule Pov(decimal units, decimal rate, decimal? limit = null) =>
        Twap(HedgeSide.Buy, units, limit, SlicingStrategy.Pov) with { ParticipationRate = rate };

    private static IReadOnlyList<MarketSample> TradedEveryMinute(decimal volume, Func<int, decimal> priceAtMinute) =>
        [.. Enumerable.Range(-1, 12).Select(minute => new MarketSample(Start.AddMinutes(minute).AddSeconds(30), priceAtMinute(minute), volume))];

    [Fact]
    public void A_pov_takes_its_share_of_what_traded_since_its_last_slice_and_expires_with_what_the_volume_did_not_allow()
    {
        var report = HedgeBacktest.Run(Pov(10m, 0.1m), Minutes(minute => 100m + minute), EveryMinute, TradedEveryMinute(5m, minute => 100m + minute));

        report.State.ShouldBe(HedgeOrderState.Expired);
        (report.Filled, report.AveragePrice, report.PeriodTradedVolume).ShouldBe((5m, 105.5m, 50m));
        (report.PeriodVolumeWeightedPrice, report.ArrivalPrice).ShouldBe((104.5m, 100m));
        report.SlippageAgainstVolumeWeightedPrice!.Value.ShouldBe(95.694m, 0.001m);
        report.Remaining.Take(3).Select(point => point.Units).ShouldBe([10m, 9.5m, 9m]);
    }

    [Fact]
    public void A_pov_counts_the_volume_traded_beyond_its_limit_once_the_market_comes_back()
    {
        var report = HedgeBacktest.Run(Pov(10m, 0.1m, limit: 100m), Minutes(minute => minute is >= 3 and <= 5 ? 110m : 100m), EveryMinute, TradedEveryMinute(5m, _ => 100m));

        report.Remaining.Select(point => point.Units).Take(8).ShouldBe([10m, 9.5m, 9m, 9m, 9m, 9m, 7m, 6.5m]);
        report.AveragePrice.ShouldBe(100m);
    }

    [Fact]
    public void A_traded_second_reaches_the_order_only_once_the_feeders_have_published_it()
    {
        var beforeTheStart = new MarketSample(Start.AddSeconds(-1), 100m, 1m);
        HedgeBacktestReport With(TimeSpan tradedBeforeTheSlice) => HedgeBacktest.Run(
            Pov(10m, 0.5m), Minutes(_ => 100m), EveryMinute, [new MarketSample(Start.AddMinutes(1) - tradedBeforeTheSlice, 100m, 4m), beforeTheStart]);

        With(HedgeBacktest.TradedSecondDelay).Remaining.Take(3).Select(point => point.Units).ShouldBe([10m, 8m, 8m]);
        With(HedgeBacktest.TradedSecondDelay - TimeSpan.FromTicks(1)).Remaining.Take(3).Select(point => point.Units).ShouldBe([10m, 10m, 8m]);
    }

    [Fact]
    public void A_pov_is_refused_when_nothing_traded_in_the_minute_before_it_starts_as_a_live_order_is()
    {
        HedgeOrderRefusal? RefusalWith(DateTimeOffset tradedAt) =>
            HedgeBacktest.Run(Pov(10m, 0.1m), Minutes(_ => 100m), EveryMinute, [new MarketSample(tradedAt, 100m, 5m)]).Refusal;

        RefusalWith(Start).ShouldBe(HedgeOrderRefusal.VolumeNotAvailable);
        RefusalWith(Start.AddMinutes(-1).AddTicks(-1)).ShouldBe(HedgeOrderRefusal.VolumeNotAvailable);
        RefusalWith(Start.AddMinutes(-1)).ShouldBeNull();
        HedgeBacktest.Run(Pov(10m, 0.6m), Minutes(_ => 100m), EveryMinute, TradedEveryMinute(5m, _ => 100m)).Refusal.ShouldBe(HedgeOrderRefusal.ParticipationRateOutOfRange);
        HedgeBacktest.Run(Twap(HedgeSide.Buy, 10m, limit: 99m, strategy: SlicingStrategy.Resting), Minutes(_ => 100m), EveryMinute, TradedEveryMinute(5m, _ => 100m)).Refusal.ShouldBe(HedgeOrderRefusal.VolumeNotAvailable);
    }

    [Fact]
    public void The_volume_weighted_price_reads_only_what_traded_during_the_period()
    {
        IReadOnlyList<MarketSample> traded = [new(Start.AddTicks(-1), 500m, 9m), new(Start, 100m, 1m), new(Start.AddMinutes(9), 104m, 3m), new(Start.AddMinutes(10), 500m, 9m)];

        var report = HedgeBacktest.Run(Twap(HedgeSide.Buy, 10m), Minutes(_ => 103m), EveryMinute, traded);

        (report.PeriodVolumeWeightedPrice, report.PeriodTradedVolume, report.SlippageAgainstVolumeWeightedPrice).ShouldBe((103m, 4m, 0m));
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
