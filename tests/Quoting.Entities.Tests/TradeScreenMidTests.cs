namespace Quoting.Entities.Tests;

public sealed class TradeScreenMidTests
{
    private static readonly DateOnly Christmas = new(2026, 12, 25);
    private static readonly QuotedOption Call60 = new(Guid.NewGuid(), "BTC", Christmas, 60_000m, QuotedRight.Call);
    private static readonly QuotedOption Call65 = new(Guid.NewGuid(), "BTC", Christmas, 65_000m, QuotedRight.Call);

    private static LegPricingTrace Priced(QuotedOption option, decimal? bid, decimal? ask) =>
        new(option.OptionId, 3_000, 0.5, 1_000, 60_400, 60_000, 1, "Smile", "PutCallParity", ScreenBid: bid, ScreenAsk: ask);

    private static Trade TradeOf(params LegPricingTrace[] pricedWith) =>
        new(Guid.NewGuid(), Guid.NewGuid(), "client-1", Call60, ClientSide.Buy, 1m, 3_000m, 1, DateTimeOffset.UnixEpoch, PricedWith: pricedWith);

    [Fact]
    public void A_single_option_trade_keeps_the_screen_mid_of_its_option()
    {
        TradeOf(Priced(Call60, 2_990m, 3_010m)).ScreenMidOf([new StrategyLeg(Call60, 1, ClientSide.Buy)]).ShouldBe(3_000m);
    }

    [Fact]
    public void A_package_nets_the_screen_mids_of_its_legs_by_ratio_and_direction()
    {
        var legs = new[] { new StrategyLeg(Call60, 1, ClientSide.Buy), new StrategyLeg(Call65, 2, ClientSide.Sell) };

        TradeOf(Priced(Call60, 2_990m, 3_010m), Priced(Call65, 1_190m, 1_210m)).ScreenMidOf(legs).ShouldBe(3_000m - (2 * 1_200m));
    }

    [Fact]
    public void A_trade_has_no_screen_mid_unless_every_leg_had_a_two_sided_screen()
    {
        var legs = new[] { new StrategyLeg(Call60, 1, ClientSide.Buy), new StrategyLeg(Call65, 1, ClientSide.Sell) };

        TradeOf(Priced(Call60, 2_990m, 3_010m), Priced(Call65, null, 1_210m)).ScreenMidOf(legs).ShouldBeNull();
        TradeOf(Priced(Call60, 2_990m, 3_010m)).ScreenMidOf(legs).ShouldBeNull();
        TradeOf().ScreenMidOf(legs).ShouldBeNull();
        (TradeOf(Priced(Call60, 2_990m, 3_010m)) with { PricedWith = null }).ScreenMidOf([new StrategyLeg(Call60, 1, ClientSide.Buy)]).ShouldBeNull();
        TradeOf(Priced(Call60, 2_990m, 3_010m)).ScreenMidOf([]).ShouldBeNull();
    }

    private static LegPricingTrace WithDelta(QuotedOption option, double delta) => Priced(option, null, null) with { Delta = delta };

    [Fact]
    public void A_trade_leaves_the_desk_the_opposite_of_the_delta_its_client_took()
    {
        StrategyLeg[] legs = [new StrategyLeg(Call60, 1, ClientSide.Buy), new StrategyLeg(Call65, 2, ClientSide.Sell)];
        var spread = TradeOf(WithDelta(Call60, 0.5), WithDelta(Call65, 0.2));

        spread.DeskDollarDeltaPerPackageOf(legs).ShouldBe(-6_000m);
        (spread with { Side = ClientSide.Sell }).DeskDollarDeltaPerPackageOf(legs).ShouldBe(6_000m);
    }

    [Fact]
    public void A_trade_whose_client_took_the_hedge_leaves_no_delta_to_the_desk() =>
        (TradeOf(WithDelta(Call60, 0.5)) with { DeltaHedge = new PackageDeltaHedge("BTC", HedgeSide.Sell, 0.5m, 60_000m) })
            .DeskDollarDeltaPerPackageOf([new StrategyLeg(Call60, 1, ClientSide.Buy)]).ShouldBe(0m);

    [Fact]
    public void The_delta_left_to_the_desk_is_unknown_unless_every_leg_was_priced_with_one()
    {
        StrategyLeg[] legs = [new StrategyLeg(Call60, 1, ClientSide.Buy), new StrategyLeg(Call65, 1, ClientSide.Sell)];

        TradeOf(WithDelta(Call60, 0.5)).DeskDollarDeltaPerPackageOf(legs).ShouldBeNull();
        TradeOf(WithDelta(Call60, 0.5), Priced(Call65, null, null)).DeskDollarDeltaPerPackageOf(legs).ShouldBeNull();
        TradeOf(WithDelta(Call60, 0.5)).DeskDollarDeltaPerPackageOf([]).ShouldBeNull();
        TradeOf().DeskDollarDeltaPerPackageOf(legs).ShouldBeNull();
        (TradeOf() with { PricedWith = null }).DeskDollarDeltaPerPackageOf(legs).ShouldBeNull();
    }
}
