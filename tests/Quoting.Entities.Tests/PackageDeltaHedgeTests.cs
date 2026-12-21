namespace Quoting.Entities.Tests;

public sealed class PackageDeltaHedgeTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 12, 15, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Christmas = new(2026, 12, 25);
    private static readonly DateOnly January = new(2027, 1, 29);
    private static readonly QuotedOption Call60 = new(Guid.NewGuid(), "BTC", Christmas, 60_000m, QuotedRight.Call);
    private static readonly QuotedOption Put55 = new(Guid.NewGuid(), "BTC", Christmas, 55_000m, QuotedRight.Put);
    private static readonly QuotedOption JanuaryCall60 = new(Guid.NewGuid(), "BTC", January, 60_000m, QuotedRight.Call);

    private static OptionPricingInputs Valued(double delta, double spot = 60_000) =>
        new(3_000, 5m, ScreenMarket.None, new PricingConditions(0.5, 6_000, 60_400, spot, 1, "Smile", "PutCallParity", Delta: delta));

    private static QuoteStream Streaming(QuotedStrategy strategy, decimal quantity, Dictionary<Guid, OptionPricingInputs> inputs, bool hedgesDelta = true)
    {
        var stream = new QuoteStream(Guid.NewGuid(), "client-1", strategy, quantity, Now, TimeSpan.FromMinutes(2), TimeSpan.FromSeconds(2), hedgesDelta: hedgesDelta);
        stream.Reprice(inputs, Now);
        return stream;
    }

    [Fact]
    public void A_client_buying_calls_delta_hedged_sells_the_underlying_that_cancels_their_delta_at_the_spot()
    {
        var stream = Streaming(QuotedStrategy.OfOneOption(Call60), 3m, new() { [Call60.OptionId] = Valued(0.5) });

        stream.DeltaHedgeOf(ClientSide.Buy, 3m).ShouldBe(new PackageDeltaHedge("BTC", HedgeSide.Sell, 1.5m, 60_000m));
        stream.DeltaHedgeOf(ClientSide.Sell, 3m).ShouldBe(new PackageDeltaHedge("BTC", HedgeSide.Buy, 1.5m, 60_000m));
        stream.DeltaHedgeOf(ClientSide.Buy, 1m).ShouldBe(new PackageDeltaHedge("BTC", HedgeSide.Sell, 0.5m, 60_000m));
    }

    [Fact]
    public void The_desk_takes_the_hedge_leg_too_so_a_hedged_trade_leaves_its_delta_flat_and_its_vega_whole()
    {
        var stream = Streaming(QuotedStrategy.OfOneOption(Call60), 3m, new() { [Call60.OptionId] = Valued(0.5) });

        var deskGreeks = stream.DeskGreeksOf(ClientSide.Buy);

        deskGreeks.ShouldBe([new ChainGreeks("BTC", Christmas, -90_000m, -180m), new ChainGreeks("BTC", DeskHedge.HeldWithoutExpiry, 90_000m, 0m)]);
        deskGreeks.Sum(chain => chain.DollarDelta).ShouldBe(0m);
        deskGreeks.Sum(chain => chain.VegaPerVolatilityPoint).ShouldBe(-180m);
    }

    [Fact]
    public void A_package_hedges_its_net_delta_across_legs_and_expiries_with_one_leg_on_the_underlying()
    {
        var calendar = QuotedStrategy.Of("Calendar", [new StrategyLeg(Call60, 1, ClientSide.Sell), new StrategyLeg(JanuaryCall60, 2, ClientSide.Buy)]);
        var riskReversal = QuotedStrategy.Of("Risk reversal", [new StrategyLeg(Call60, 1, ClientSide.Buy), new StrategyLeg(Put55, 1, ClientSide.Sell)]);

        Streaming(calendar, 1m, new() { [Call60.OptionId] = Valued(0.5), [JanuaryCall60.OptionId] = Valued(0.55) })
            .DeltaHedgeOf(ClientSide.Buy, 1m)
            .ShouldBe(new PackageDeltaHedge("BTC", HedgeSide.Sell, 0.6m, 60_000m));
        Streaming(riskReversal, 2m, new() { [Call60.OptionId] = Valued(0.4), [Put55.OptionId] = Valued(-0.25) })
            .DeltaHedgeOf(ClientSide.Buy, 2m)
            .ShouldBe(new PackageDeltaHedge("BTC", HedgeSide.Sell, 1.3m, 60_000m));
    }

    [Fact]
    public void Nothing_is_hedged_unless_asked_nor_without_a_delta_or_a_spot()
    {
        Streaming(QuotedStrategy.OfOneOption(Call60), 3m, new() { [Call60.OptionId] = Valued(0.5) }, hedgesDelta: false).DeltaHedgeOf(ClientSide.Buy, 3m).ShouldBeNull();
        Streaming(QuotedStrategy.OfOneOption(Call60), 3m, new() { [Call60.OptionId] = Valued(0) }).DeltaHedgeOf(ClientSide.Buy, 3m).ShouldBeNull();
        Streaming(QuotedStrategy.OfOneOption(Call60), 3m, new() { [Call60.OptionId] = Valued(0.5, double.NaN) }).DeltaHedgeOf(ClientSide.Buy, 3m).ShouldBeNull();
        Streaming(QuotedStrategy.OfOneOption(Call60), 3m, new() { [Call60.OptionId] = Valued(0.5, 0) }).DeltaHedgeOf(ClientSide.Buy, 3m).ShouldBeNull();
        Streaming(QuotedStrategy.OfOneOption(Call60), 3m, []).DeskGreeksOf(ClientSide.Buy).ShouldBe([new ChainGreeks("BTC", Christmas, 0m, 0m)]);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(0)]
    [InlineData(-60_000)]
    public void A_delta_is_never_hedged_at_a_spot_that_is_not_a_price(double spot)
    {
        PackageDeltaHedge.Cancelling("BTC", 30_000m, spot).ShouldBeNull();
    }

    [Fact]
    public void A_hedge_too_small_to_count_in_units_is_no_hedge()
    {
        PackageDeltaHedge.Cancelling("BTC", 0.000000001m, 60_000).ShouldBeNull();
        PackageDeltaHedge.Cancelling("BTC", 0m, 60_000).ShouldBeNull();
        PackageDeltaHedge.Cancelling("BTC", -30_000m, 60_000)!.ClientDollarDelta.ShouldBe(30_000m);
    }

    [Fact]
    public void The_trade_keeps_the_hedge_leg_of_the_quantity_traded_and_the_request_keeps_the_choice_through_a_restart()
    {
        var stream = Streaming(QuotedStrategy.OfOneOption(Call60), 3m, new() { [Call60.OptionId] = Valued(0.5) });
        var quote = stream.CurrentQuote!.Value;

        var acceptance = stream.Accept(quote.Version, ClientSide.Buy, seenPrice: null, Guid.NewGuid(), Now, quantity: 2m);

        acceptance.Trade!.DeltaHedge.ShouldBe(new PackageDeltaHedge("BTC", HedgeSide.Sell, 1m, 60_000m));
        stream.Decisions[0].Detail.ShouldEndWith("delta hedged");
        var restored = QuoteStream.Restore(stream.Snapshot(), TimeSpan.FromSeconds(2));
        restored.HedgesDelta.ShouldBeTrue();
        restored.Trade!.DeltaHedge.ShouldBe(acceptance.Trade.DeltaHedge);
    }

    [Fact]
    public void A_request_not_hedged_says_nothing_of_a_hedge_in_its_decision()
    {
        Streaming(QuotedStrategy.OfOneOption(Call60), 3m, [], hedgesDelta: false).Decisions[0].Detail.ShouldNotContain("hedged");
    }
}
