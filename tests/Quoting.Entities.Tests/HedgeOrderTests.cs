namespace Quoting.Entities.Tests;

public sealed class HedgeOrderTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 22, 14, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset End = Start.AddHours(1);
    private static readonly SlicingSchedule Twap = new(SlicingStrategy.Twap, HedgeSide.Sell, 2m, Start, End, null, 0m, null);

    [Fact]
    public void An_order_is_refused_without_units_with_a_deadline_before_its_start_or_already_past_and_as_pov_without_a_volume_feed()
    {
        HedgeOrder.RefusalOf(Twap, Start).ShouldBeNull();
        HedgeOrder.RefusalOf(Twap with { Units = 0m }, Start).ShouldBe(HedgeOrderRefusal.NothingToHedge);
        HedgeOrder.RefusalOf(Twap with { EndsAt = Start }, Start.AddHours(-1)).ShouldBe(HedgeOrderRefusal.DeadlineBeforeStart);
        HedgeOrder.RefusalOf(Twap, End).ShouldBe(HedgeOrderRefusal.DeadlinePassed);
        HedgeOrder.RefusalOf(Twap with { Strategy = SlicingStrategy.Pov, ParticipationRate = 0.1m }, Start).ShouldBe(HedgeOrderRefusal.VolumeNotAvailable);
        HedgeOrder.RefusalOf(Twap with { Strategy = SlicingStrategy.Pov, ParticipationRate = 0.1m }, Start, isVolumeTraded: true).ShouldBeNull();
        HedgeOrder.RefusalOf(Twap with { Strategy = SlicingStrategy.Pov, ParticipationRate = HedgeOrder.HighestParticipationRate }, Start, isVolumeTraded: true).ShouldBeNull();
        HedgeOrder.RefusalOf(Twap with { Strategy = SlicingStrategy.Pov, ParticipationRate = 0m }, Start, isVolumeTraded: true).ShouldBe(HedgeOrderRefusal.ParticipationRateOutOfRange);
        HedgeOrder.RefusalOf(Twap with { Strategy = SlicingStrategy.Pov, ParticipationRate = 0.51m }, Start, isVolumeTraded: true).ShouldBe(HedgeOrderRefusal.ParticipationRateOutOfRange);
        HedgeOrder.RefusalOf(Twap, Start, isVolumeTraded: true).ShouldBeNull();
        HedgeOrder.RefusalOf(Twap with { Strategy = SlicingStrategy.Vwap }, Start).ShouldBeNull();
    }

    [Fact]
    public void A_working_order_slices_its_target_records_its_fills_and_is_done_once_filled()
    {
        var order = new HedgeOrder(Twap, 60_000m);

        var first = order.SliceAt(Start.AddMinutes(30), 60_100m);
        order.RecordFill(first, 60_100m);
        var second = order.SliceAt(End, 59_900m);
        order.RecordFill(second, 59_900m);

        (first, second).ShouldBe((1m, 1m));
        order.State.ShouldBe(HedgeOrderState.Done);
        order.IsOver.ShouldBeTrue();
        order.AveragePrice.ShouldBe(60_000m);
        order.TimeWeightedPrice.ShouldBe(60_000m);
        order.ArrivalPrice.ShouldBe(60_000m);
        order.SliceAt(End, 60_000m).ShouldBe(0m);
    }

    [Fact]
    public void Without_a_market_price_or_while_paused_nothing_is_sliced_and_a_resumed_order_catches_up()
    {
        var order = new HedgeOrder(Twap, null);

        order.SliceAt(Start.AddMinutes(30), null).ShouldBe(0m);
        order.Samples.ShouldBeEmpty();
        order.Pause().ShouldBeTrue();
        order.Pause().ShouldBeFalse();
        order.SliceAt(Start.AddMinutes(30), 60_000m).ShouldBe(0m);
        order.Resume().ShouldBeTrue();
        order.Resume().ShouldBeFalse();
        order.SliceAt(Start.AddMinutes(45), 60_000m).ShouldBe(1.5m);
        order.AveragePrice.ShouldBeNull();
    }

    [Fact]
    public void Past_its_deadline_an_order_sends_what_remains_once_within_its_limit_then_expires_with_what_it_filled()
    {
        var closing = new HedgeOrder(Twap with { LimitPrice = 59_000m }, null);
        closing.RecordFill(0.5m, 60_000m);

        closing.SliceAt(End.AddSeconds(1), 58_000m).ShouldBe(0m);
        closing.SliceAt(End.AddSeconds(2), 60_000m).ShouldBe(1.5m);
        closing.State.ShouldBe(HedgeOrderState.Working);
        closing.SliceAt(End + HedgeOrder.ClosingWindow, 60_000m).ShouldBe(1.5m);
        closing.SliceAt(End + HedgeOrder.ClosingWindow + TimeSpan.FromSeconds(1), 60_000m).ShouldBe(0m);
        closing.State.ShouldBe(HedgeOrderState.Expired);
        closing.Cancel().ShouldBeFalse();
    }

    [Fact]
    public void An_order_cancelled_stays_cancelled_and_one_filled_late_is_done()
    {

        var cancelled = new HedgeOrder(Twap, null);
        cancelled.Cancel().ShouldBeTrue();
        cancelled.Resume().ShouldBeFalse();
        cancelled.SliceAt(Start.AddMinutes(30), 60_000m).ShouldBe(0m);
        cancelled.State.ShouldBe(HedgeOrderState.Cancelled);

        var filledLate = HedgeOrder.Restored(Twap, null, HedgeOrderState.Working, 2m, 120_000m, []);
        filledLate.SliceAt(Start.AddMinutes(5), 60_000m).ShouldBe(0m);
        filledLate.State.ShouldBe(HedgeOrderState.Done);
    }

    [Fact]
    public void A_restored_order_keeps_its_state_fills_and_only_its_latest_samples_and_slices_round_down_to_a_hundred_millionth()
    {
        var samples = Enumerable.Range(0, HedgeOrder.KeptSamples + 10).Select(minute => new MarketSample(Start.AddSeconds(minute), minute, 0m));
        var restored = HedgeOrder.Restored(Twap with { Units = 1m }, 59_000m, HedgeOrderState.Paused, 0.25m, 15_000m, samples);

        restored.State.ShouldBe(HedgeOrderState.Paused);
        restored.Filled.ShouldBe(0.25m);
        restored.AveragePrice.ShouldBe(60_000m);
        restored.Samples.Count.ShouldBe(HedgeOrder.KeptSamples);
        restored.Samples[0].Price.ShouldBe(10m);
        restored.Resume();
        restored.SliceAt(Start.AddMilliseconds(1), 60_000m).ShouldBe(0m);
        restored.SliceAt(Start.AddMinutes(20), 60_000m).ShouldBe(0.08333333m);
        restored.Samples.Count.ShouldBe(HedgeOrder.KeptSamples);
    }

    [Fact]
    public void The_benchmark_period_of_an_order_ends_now_until_its_deadline_and_at_its_deadline_after()
    {
        var start = new DateTimeOffset(2026, 12, 21, 9, 0, 0, TimeSpan.Zero);
        var order = new HedgeOrder(new SlicingSchedule(SlicingStrategy.Twap, HedgeSide.Buy, 1m, start, start.AddMinutes(10), null, 0m, null), 100m);

        order.BenchmarkPeriodEndAt(start.AddMinutes(4)).ShouldBe(start.AddMinutes(4));
        order.BenchmarkPeriodEndAt(start.AddMinutes(10)).ShouldBe(start.AddMinutes(10));
        order.BenchmarkPeriodEndAt(start.AddMinutes(25)).ShouldBe(start.AddMinutes(10));
    }

    [Fact]
    public void A_working_order_may_be_paused_or_cancelled_a_paused_one_resumed_or_cancelled_and_one_over_nothing()
    {
        var order = new HedgeOrder(Twap, null);

        order.AllowedActions.ShouldBe([HedgeOrderAction.Pause, HedgeOrderAction.Cancel]);
        order.Pause();
        order.AllowedActions.ShouldBe([HedgeOrderAction.Resume, HedgeOrderAction.Cancel]);
        order.Cancel();
        order.AllowedActions.ShouldBeEmpty();
        HedgeOrder.Restored(Twap, null, HedgeOrderState.Done, 2m, 120_000m, []).AllowedActions.ShouldBeEmpty();
        HedgeOrder.Restored(Twap, null, HedgeOrderState.Expired, 1m, 60_000m, []).AllowedActions.ShouldBeEmpty();
    }

    [Fact]
    public void A_pov_order_takes_its_share_of_what_the_venues_traded_since_its_last_slice_never_more_than_what_remains()
    {
        var order = new HedgeOrder(Twap with { Strategy = SlicingStrategy.Pov, ParticipationRate = 0.1m }, null);

        order.SliceAt(Start.AddMinutes(1), 60_000m).ShouldBe(0m);
        order.SliceAt(Start.AddMinutes(2), 60_000m, venueVolumeSinceLastSlice: 4.5m).ShouldBe(0.45m);
        order.SliceAt(Start.AddMinutes(3), 60_000m, venueVolumeSinceLastSlice: 100m).ShouldBe(2m);
        order.RecordFill(1.5m, 60_000m);
        order.SliceAt(Start.AddMinutes(4), 60_000m, venueVolumeSinceLastSlice: 100m).ShouldBe(0.5m);
    }

    [Fact]
    public void A_resting_order_needs_a_limit_away_from_the_market_a_shown_size_within_its_units_and_a_traded_market()
    {
        var offer = Twap with { Strategy = SlicingStrategy.Resting, LimitPrice = 60_000m };

        HedgeOrder.RefusalOf(offer, Start, isVolumeTraded: true, marketPrice: 59_999m).ShouldBeNull();
        HedgeOrder.RefusalOf(offer, Start, isVolumeTraded: true).ShouldBeNull();
        HedgeOrder.RefusalOf(offer with { ShownSize = 2m }, Start, isVolumeTraded: true, marketPrice: 59_999m).ShouldBeNull();
        HedgeOrder.RefusalOf(offer, Start, isVolumeTraded: true, marketPrice: 60_000m).ShouldBe(HedgeOrderRefusal.LimitCrossesTheMarket);
        HedgeOrder.RefusalOf(offer with { Side = HedgeSide.Buy }, Start, isVolumeTraded: true, marketPrice: 59_999m).ShouldBe(HedgeOrderRefusal.LimitCrossesTheMarket);
        HedgeOrder.RefusalOf(offer with { LimitPrice = null }, Start, isVolumeTraded: true).ShouldBe(HedgeOrderRefusal.NoLimitPrice);
        HedgeOrder.RefusalOf(offer with { LimitPrice = 0m }, Start, isVolumeTraded: true).ShouldBe(HedgeOrderRefusal.NoLimitPrice);
        HedgeOrder.RefusalOf(offer with { ShownSize = 0m }, Start, isVolumeTraded: true).ShouldBe(HedgeOrderRefusal.ShownSizeOutOfRange);
        HedgeOrder.RefusalOf(offer with { ShownSize = 2.1m }, Start, isVolumeTraded: true).ShouldBe(HedgeOrderRefusal.ShownSizeOutOfRange);
        HedgeOrder.RefusalOf(offer, Start).ShouldBe(HedgeOrderRefusal.VolumeNotAvailable);
    }

    [Fact]
    public void A_resting_order_never_crosses_the_market_not_even_past_its_deadline_and_expires_with_what_it_filled()
    {
        var order = new HedgeOrder(Twap with { Strategy = SlicingStrategy.Resting, LimitPrice = 60_000m }, 59_000m);

        order.SliceAt(Start.AddMinutes(30), 61_000m, 100m).ShouldBe(0m);
        order.SliceAt(End.AddSeconds(30), 61_000m).ShouldBe(0m);
        order.State.ShouldBe(HedgeOrderState.Working);
        order.SliceAt(End + HedgeOrder.ClosingWindow + TimeSpan.FromTicks(1), 61_000m).ShouldBe(0m);
        order.State.ShouldBe(HedgeOrderState.Expired);
    }

    [Fact]
    public void A_pov_order_past_its_deadline_takes_only_its_share_of_the_last_volume_then_expires_with_what_it_filled()
    {
        var order = new HedgeOrder(Twap with { Strategy = SlicingStrategy.Pov, ParticipationRate = 0.1m, LimitPrice = 59_000m }, null);

        order.SliceAt(End.AddSeconds(1), 60_000m).ShouldBe(0m);
        order.SliceAt(End.AddSeconds(2), 60_000m, venueVolumeSinceLastSlice: 3m).ShouldBe(0.3m);
        order.SliceAt(End.AddSeconds(3), 58_000m, venueVolumeSinceLastSlice: 3m).ShouldBe(0m);
        order.SliceAt(End.AddSeconds(4), 60_000m, venueVolumeSinceLastSlice: -3m).ShouldBe(0m);
        order.SliceAt(End.AddSeconds(5), 60_000m, venueVolumeSinceLastSlice: 1_000m).ShouldBe(2m);
        order.RecordFill(0.3m, 60_000m);
        order.SliceAt(End + HedgeOrder.ClosingWindow + TimeSpan.FromTicks(1), 60_000m, venueVolumeSinceLastSlice: 3m).ShouldBe(0m);
        (order.State, order.Filled).ShouldBe((HedgeOrderState.Expired, 0.3m));
    }
}
