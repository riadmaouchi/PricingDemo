namespace Quoting.Entities.Tests;

public sealed class MarkOutTests
{
    private static readonly DateTimeOffset ExecutedAt = new(2026, 12, 20, 14, 0, 0, TimeSpan.Zero);
    private static readonly QuotedOption Call60 = new(Guid.NewGuid(), "BTC", new DateOnly(2026, 12, 25), 60_000m, QuotedRight.Call);
    private static readonly QuotedOption Call65 = new(Guid.NewGuid(), "BTC", new DateOnly(2026, 12, 25), 65_000m, QuotedRight.Call);

    private static Trade TradeAt(ClientSide side, decimal price) =>
        new(Guid.NewGuid(), Guid.NewGuid(), "client-1", Call60, side, 2m, price, 1, ExecutedAt);

    private static OptionPricingInputs Inputs(double theoreticalValue, decimal? bid, decimal? ask) =>
        new(theoreticalValue, 5m, new ScreenMarket(bid, 1m, ask, 1m));

    [Fact]
    public void The_mid_of_a_leg_is_the_screen_mid_and_its_theoretical_value_when_the_screen_is_one_sided()
    {
        MarkOut.MidOf(Inputs(3_601.3, 3_590m, 3_620m)).ShouldBe(3_605m);
        MarkOut.MidOf(Inputs(3_601.3, null, 3_620m)).ShouldBe(3_601.3m);
        MarkOut.MidOf(Inputs(3_601.3, 3_630m, 3_620m)).ShouldBe(3_601.3m);
        MarkOut.MidOf(Inputs(double.NaN, null, null)).ShouldBeNull();
    }

    [Fact]
    public void A_package_mid_adds_its_legs_by_ratio_and_direction_and_is_unknown_while_a_leg_is()
    {
        var spread = QuotedStrategy.Of("Call spread", [new StrategyLeg(Call60, 1, ClientSide.Buy), new StrategyLeg(Call65, 2, ClientSide.Sell)]);

        MarkOut.PackageMidOf(spread, new Dictionary<Guid, decimal> { [Call60.OptionId] = 3_605m, [Call65.OptionId] = 1_200m }).ShouldBe(1_205m);
        MarkOut.PackageMidOf(spread, new Dictionary<Guid, decimal> { [Call60.OptionId] = 3_605m }).ShouldBeNull();
    }

    [Fact]
    public void The_desk_marks_out_positive_when_the_market_moves_its_way_whatever_the_client_side()
    {
        MarkOut.PointOf(TradeAt(ClientSide.Buy, 3_615m), TimeSpan.FromSeconds(10), 3_600m, ExecutedAt.AddSeconds(10))
            .ShouldBe(new MarkOutPoint(10_000, 3_600m, 15m, ExecutedAt.AddSeconds(10)));
        MarkOut.PointOf(TradeAt(ClientSide.Sell, 3_590m), TimeSpan.FromSeconds(1), 3_600m, ExecutedAt.AddSeconds(1))
            .DeskMarkOutPerPackage.ShouldBe(10m);
        MarkOut.PointOf(TradeAt(ClientSide.Buy, 3_615m), TimeSpan.FromSeconds(60), 3_640m, ExecutedAt.AddSeconds(60))
            .DeskMarkOutPerPackage.ShouldBe(-25m);
    }

    [Fact]
    public void Each_horizon_is_due_once_in_order_and_the_mark_out_ends_with_the_last_one_or_after_two_minutes()
    {
        var trade = TradeAt(ClientSide.Buy, 3_615m);
        var oneSecond = new MarkOutPoint(1_000, 3_600m, 15m, ExecutedAt.AddSeconds(1));

        MarkOutSchedule.Default.NextHorizonDue(trade, [], ExecutedAt.AddMilliseconds(999)).ShouldBeNull();
        MarkOutSchedule.Default.NextHorizonDue(trade, [], ExecutedAt.AddSeconds(1)).ShouldBe(TimeSpan.FromSeconds(1));
        MarkOutSchedule.Default.NextHorizonDue(trade, [oneSecond], ExecutedAt.AddSeconds(5)).ShouldBeNull();
        MarkOutSchedule.Default.NextHorizonDue(trade, [oneSecond], ExecutedAt.AddSeconds(61)).ShouldBe(TimeSpan.FromSeconds(10));

        MarkOutSchedule.Default.IsComplete(null, [], ExecutedAt).ShouldBeTrue();
        MarkOutSchedule.Default.IsComplete(trade, [oneSecond], ExecutedAt.AddSeconds(30)).ShouldBeFalse();
        MarkOutSchedule.Default.IsComplete(trade, [oneSecond], ExecutedAt.AddMinutes(2)).ShouldBeTrue();
        MarkOutSchedule.Default.IsComplete(trade, [oneSecond, oneSecond with { HorizonInMilliseconds = 10_000 }, oneSecond with { HorizonInMilliseconds = 60_000 }], ExecutedAt.AddSeconds(60)).ShouldBeTrue();
    }
}
