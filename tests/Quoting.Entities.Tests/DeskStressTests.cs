namespace Quoting.Entities.Tests;

public sealed class DeskStressTests
{
    private static readonly DateOnly Christmas = new(2026, 12, 25);
    private static readonly DateOnly January = new(2027, 1, 29);
    private static readonly Guid Call = new("00000000-0000-0000-0000-000000000001");
    private static readonly Guid Put = new("00000000-0000-0000-0000-000000000002");
    private static readonly StressGrid TwoByTwo = new([-10, 10], [0, 5]);
    private static readonly Dictionary<string, double> Spots = new() { ["BTC"] = 60_000 };

    private static readonly Dictionary<Guid, OptionUnderStress> Options = new()
    {
        [Call] = new OptionUnderStress(3_000, [1_000, 7_000, 1_500, 7_500]),
        [Put] = new OptionUnderStress(2_000, [6_000, 500, 6_500, 900]),
    };

    private static StressedChain Chain(DateOnly expiry, IReadOnlyList<HeldUnits>? units, decimal dollarDelta = 0m, decimal vega = 0m, string underlyingSymbol = "BTC") =>
        new(new ChainGreeks(underlyingSymbol, expiry, dollarDelta, vega), units);

    [Fact]
    public void The_moves_go_through_every_spot_for_each_volatility()
    {
        TwoByTwo.ListMoves().ShouldBe([new MarketMove(-10, 0), new MarketMove(10, 0), new MarketMove(-10, 5), new MarketMove(10, 5)]);
        StressGrid.Default.ListMoves().Count.ShouldBe(36);
        StressGrid.Default.ListMoves().ShouldContain(new MarketMove(0, 0));
    }

    [Fact]
    public void Each_option_is_worth_its_revalued_change_for_the_units_held()
    {
        var stress = DeskStress.Of(TwoByTwo, [Chain(Christmas, [new HeldUnits(Call, -2m), new HeldUnits(Put, 1m)])], Options, Spots);

        var bitcoin = stress.Underlyings.ShouldHaveSingleItem();
        bitcoin.UnderlyingSymbol.ShouldBe("BTC");
        bitcoin.ProfitAndLoss.ShouldBe([8_000m, -9_500m, 7_500m, -10_100m]);
        bitcoin.EstimatedExpiries.ShouldBeEmpty();
    }

    [Fact]
    public void A_hedge_on_the_underlying_moves_with_the_spot_and_not_with_the_volatility()
    {
        var stress = DeskStress.Of(TwoByTwo, [Chain(DeskHedge.HeldWithoutExpiry, [new HeldUnits(HeldUnits.Underlying, 0.5m)], dollarDelta: 1m)], Options, Spots);

        stress.Underlyings.ShouldHaveSingleItem().ProfitAndLoss.ShouldBe([-3_000m, 3_000m, -3_000m, 3_000m]);
    }

    [Fact]
    public void A_chain_that_cannot_be_revalued_is_estimated_from_its_greeks_and_told()
    {
        var unknown = Guid.NewGuid();
        var options = new Dictionary<Guid, OptionUnderStress>(Options)
        {
            [unknown] = new OptionUnderStress(1, [double.NaN, 1, 1, 1]),
            [Put] = new OptionUnderStress(1, [1, 1]),
        };
        StressedChain[] chains =
        [
            Chain(January, null, 10_000m, 100m),
            Chain(Christmas, [new HeldUnits(Call, 1m), new HeldUnits(unknown, 1m)], 20_000m, 10m),
            Chain(new DateOnly(2027, 3, 26), [new HeldUnits(Put, 1m)], 1_000m),
            Chain(new DateOnly(2027, 6, 25), [new HeldUnits(Guid.NewGuid(), 1m)], 1_000m),
        ];

        var bitcoin = DeskStress.Of(TwoByTwo, chains, options, Spots).Underlyings.ShouldHaveSingleItem();

        bitcoin.ProfitAndLoss.ShouldBe([-3_200m, 3_200m, -2_650m, 3_750m]);
        bitcoin.EstimatedExpiries.ShouldBe([Christmas, January, new DateOnly(2027, 3, 26), new DateOnly(2027, 6, 25)]);
    }

    [Fact]
    public void A_hedge_without_a_spot_is_estimated_from_its_dollar_delta()
    {
        var stress = DeskStress.Of(TwoByTwo, [Chain(DeskHedge.HeldWithoutExpiry, [new HeldUnits(HeldUnits.Underlying, 1m)], dollarDelta: 50_000m, underlyingSymbol: "ETH")], Options, Spots);

        stress.Underlyings.ShouldHaveSingleItem().ProfitAndLoss.ShouldBe([-5_000m, 5_000m, -5_000m, 5_000m]);
        stress.Underlyings[0].EstimatedExpiries.ShouldBe([DeskHedge.HeldWithoutExpiry]);
    }

    [Fact]
    public void The_desk_adds_up_its_underlyings_moving_together()
    {
        var stress = DeskStress.Of(
            TwoByTwo,
            [Chain(Christmas, null, 10_000m, underlyingSymbol: "ETH"), Chain(Christmas, [new HeldUnits(Call, 1m)]), Chain(January, null, 10_000m)],
            Options,
            Spots);

        stress.Underlyings.Select(underlying => underlying.UnderlyingSymbol).ShouldBe(["BTC", "ETH"]);
        stress.SumProfitAndLoss().ShouldBe([-4_000m, 6_000m, -3_500m, 6_500m]);
        DeskStress.Of(TwoByTwo, [], Options, Spots).SumProfitAndLoss().ShouldBe([0m, 0m, 0m, 0m]);
    }

    [Fact]
    public void Amounts_are_rounded_to_the_cent()
    {
        var stress = DeskStress.Of(TwoByTwo, [Chain(Christmas, null, 1.23m)], Options, Spots);

        stress.Underlyings.ShouldHaveSingleItem().ProfitAndLoss[0].ShouldBe(-0.12m);
    }

    [Fact]
    public void The_worst_move_is_the_largest_loss_and_there_is_none_without_a_loss()
    {
        DeskStress.WorstMoveOf([10m, -5m, -20m, -20m, 3m]).ShouldBe(2);
        DeskStress.WorstMoveOf([-1m, 10m]).ShouldBe(0);
        DeskStress.WorstMoveOf([0m, 10m]).ShouldBeNull();
        DeskStress.WorstMoveOf([]).ShouldBeNull();
    }

    [Theory]
    [InlineData(HedgeSide.Buy, 2)]
    [InlineData(HedgeSide.Sell, -2)]
    public void A_desk_hedge_holds_units_of_the_underlying_and_a_package_hedge_the_other_side_of_its_client(HedgeSide side, int deskUnits)
    {
        var hedge = new DeskHedge(Guid.NewGuid(), "BTC", side, 2m, 60_000m, "simulated", DateTimeOffset.UnixEpoch, "alice").Holdings;
        var package = new PackageDeltaHedge("BTC", side, 2m, 60_000m).DeskHoldings;

        (hedge.UnderlyingSymbol, hedge.ExpiryDate, package.UnderlyingSymbol, package.ExpiryDate).ShouldBe(("BTC", DeskHedge.HeldWithoutExpiry, "BTC", DeskHedge.HeldWithoutExpiry));
        hedge.Units.ShouldBe([new HeldUnits(HeldUnits.Underlying, deskUnits)]);
        package.Units.ShouldBe([new HeldUnits(HeldUnits.Underlying, -deskUnits)]);
    }

    [Fact]
    public void A_trade_holds_the_units_of_each_leg_on_its_chain_then_its_delta_hedge()
    {
        var bought = new QuotedOption(Call, "BTC", Christmas, 60_000m, QuotedRight.Call);
        var sold = new QuotedOption(Put, "BTC", January, 65_000m, QuotedRight.Put);
        var strategy = QuotedStrategy.Of("Package", [new StrategyLeg(bought, 1, ClientSide.Buy), new StrategyLeg(sold, 2, ClientSide.Sell)]);
        var stream = new QuoteStream(Guid.NewGuid(), "client-1", strategy, 3m, DateTimeOffset.UnixEpoch, TimeSpan.FromMinutes(2), TimeSpan.FromSeconds(2), hedgesDelta: true) { ContractMultiplier = 100m };
        var inputs = new OptionPricingInputs(3_000, 5m, ScreenMarket.None, new PricingConditions(0.5, 6_000, 60_400, 60_000, 1, "Smile", "PutCallParity", Delta: 0.5));
        stream.Reprice(new Dictionary<Guid, OptionPricingInputs> { [Call] = inputs, [Put] = inputs }, DateTimeOffset.UnixEpoch);

        var holdings = stream.DeskHoldingsOf(ClientSide.Buy, 2m);

        holdings.Select(chain => chain.ExpiryDate).ShouldBe([Christmas, January, DeskHedge.HeldWithoutExpiry]);
        holdings[0].Units.ShouldBe([new HeldUnits(Call, -200m)]);
        holdings[1].Units.ShouldBe([new HeldUnits(Put, 400m)]);
        holdings[2].Units.ShouldBe([new HeldUnits(HeldUnits.Underlying, -100m)]);
        stream.DeskHoldingsOf(ClientSide.Sell, 2m)[0].Units.ShouldBe([new HeldUnits(Call, 200m)]);
        stream.DeskGreeksOf(ClientSide.Buy, 2m).Select(chain => (chain.UnderlyingSymbol, chain.ExpiryDate)).ShouldBe(holdings.Select(chain => (chain.UnderlyingSymbol, chain.ExpiryDate)));
    }

    [Fact]
    public void The_desk_is_stressed_up_to_thirty_percent_either_way_and_more_on_a_rise_of_volatility()
    {
        StressGrid.Default.SpotMovesInPercent.ShouldBe([-30, -20, -10, -5, 0, 5, 10, 20, 30]);
        StressGrid.Default.VolatilityMovesInPoints.ShouldBe([-10, 0, 10, 25]);
    }
}
