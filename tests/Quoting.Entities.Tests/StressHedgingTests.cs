using FsCheck.Xunit;

namespace Quoting.Entities.Tests;

public sealed class StressHedgingTests
{
    private const double Spot = 1_000;
    private static readonly DateOnly Expiry = new(2027, 1, 29);
    private static readonly StressGrid Grid = new([-20, 0, 20], [0]);

    private static HedgingOption Straddle(double cost = 1, decimal step = 1m, decimal most = 100m, decimal sold = 0m) =>
        new(Guid.NewGuid(), Expiry, [150, 0, 150], cost, step, most, sold);

    [Fact]
    public void A_loss_on_one_side_only_is_hedged_by_the_underlying_alone()
    {
        var hedging = new StressHedging(Grid, [-400m, 0m, 400m], Spot);

        hedging.None.WorstLoss.ShouldBe(400m);
        hedging.WithTheUnderlyingOnly().ShouldBe(new StressHedge(null, 0m, -2m, 0m, 0m));
        hedging.WithTheDeltaOnly(2_000m).ShouldBe(new StressHedge(null, 0m, -2m, 0m, 0m));
    }

    [Fact]
    public void A_loss_on_both_sides_needs_an_option()
    {
        var hedging = new StressHedging(Grid, [-1_500m, 0m, -1_500m], Spot);
        var straddle = Straddle();

        hedging.WithTheUnderlyingOnly().ShouldBe(new StressHedge(null, 0m, 0m, 1_500m, 0m));
        hedging.With(straddle).ShouldBe(new StressHedge(straddle, 10m, 0m, 0m, 10m));
    }

    [Fact]
    public void The_underlying_balances_what_the_option_leaves_on_one_side()
    {
        var hedging = new StressHedging(Grid, [-1_700m, 0m, -1_300m], Spot);
        var straddle = Straddle();

        hedging.WithTheUnderlyingOnly().ShouldBe(new StressHedge(null, 0m, -1m, 1_500m, 0m));
        hedging.With(straddle).ShouldBe(new StressHedge(straddle, 10m, -1m, 0m, 10m));
    }

    [Fact]
    public void An_option_dearer_than_the_loss_it_removes_is_not_bought()
    {
        var hedging = new StressHedging(Grid, [-1_500m, 0m, -1_500m], Spot);

        hedging.With(Straddle(cost: 151)).ShouldBe(new StressHedge(null, 0m, 0m, 1_500m, 0m));
        hedging.Ranked([Straddle(cost: 151)], 5).ShouldBeEmpty();
    }

    [Fact]
    public void The_quantity_follows_the_step_and_the_size_the_market_offers()
    {
        var hedging = new StressHedging(Grid, [-1_500m, 0m, -1_500m], Spot);

        hedging.With(Straddle(step: 4m)).OptionUnits.ShouldBe(12m);
        hedging.With(Straddle(most: 6m)).OptionUnits.ShouldBe(6m);
        hedging.With(Straddle(most: 6m)).WorstLoss.ShouldBe(600m);
    }

    [Fact]
    public void The_desk_never_sells_more_than_the_option_it_holds()
    {
        var losingOnTheCalm = new StressHedging(new StressGrid([-20, 0, 20], [0]), [900m, -900m, 900m], Spot);
        var losingWhenCalm = Straddle() with { ChangesPerUnit = [0, -100, 0] };

        losingOnTheCalm.With(losingWhenCalm).OptionUnits.ShouldBe(0m);
        losingOnTheCalm.With(losingWhenCalm with { MostUnitsSold = 3m }).OptionUnits.ShouldBe(-3m);
        losingOnTheCalm.With(losingWhenCalm with { MostUnitsSold = 30m }).OptionUnits.ShouldBe(-9m);
    }

    [Fact]
    public void The_cheapest_protection_comes_first()
    {
        var hedging = new StressHedging(Grid, [-1_500m, 0m, -1_500m], Spot);
        HedgingOption[] options = [Straddle(cost: 9), Straddle(cost: 2), Straddle(cost: 5)];

        hedging.Ranked(options, 2).Select(hedge => hedge.Option!.CostPerUnit).ShouldBe([2, 5]);
    }

    [Property]
    public bool No_quantity_of_underlying_does_better(short fall, short calm, short rise, sbyte other)
    {
        var hedging = new StressHedging(Grid, [fall, calm, rise], Spot);

        return hedging.WithTheUnderlyingOnly().WorstLoss <= hedging.WithTheDeltaOnly(other * 1_000m).WorstLoss + 0.01m
            && hedging.WithTheUnderlyingOnly().WorstLoss <= hedging.None.WorstLoss + 0.01m;
    }

    [Property]
    public bool No_quantity_of_the_option_does_better(short fall, short calm, short rise, byte units)
    {
        var hedging = new StressHedging(Grid, [fall, calm, rise], Spot);
        var exactly = Straddle(most: units) with { UnitStep = Math.Max(1m, units), CostPerUnit = 0 };

        return hedging.With(Straddle(most: 255m)).WorstLossAndCost <= hedging.With(exactly).WorstLoss + units + 0.01m;
    }

    [Property]
    public bool The_underlying_does_as_well_as_an_exhaustive_search(short[] amounts)
    {
        var grid = new StressGrid([-20, -10, 0, 10, 20], [0, 10]);
        decimal[] held = [.. Enumerable.Range(0, 10).Select(move => amounts.Length == 0 ? 0m : (decimal)amounts[move % amounts.Length] * (move < 5 ? 1 : 2))];
        var hedge = new StressHedging(grid, held, Spot).WithTheUnderlyingOnly();
        var smallest = Enumerable.Range(-8_000, 16_001).Min(tenths => LossWith(held, grid, tenths / 10d));

        return hedge.WorstLoss <= smallest + 0.02m && hedge.WorstLoss >= smallest - 10.02m;
    }

    [Fact]
    public void The_smallest_trade_that_reaches_the_smallest_loss_is_chosen()
    {
        new StressHedging(Grid, [-500m, -300m, 900m], Spot).WithTheUnderlyingOnly().ShouldBe(new StressHedge(null, 0m, -1m, 300m, 0m));
        new StressHedging(Grid, [900m, -300m, -500m], Spot).WithTheUnderlyingOnly().ShouldBe(new StressHedge(null, 0m, 1m, 300m, 0m));
        new StressHedging(Grid, [-100m, -300m, -200m], Spot).WithTheUnderlyingOnly().ShouldBe(new StressHedge(null, 0m, 0m, 300m, 0m));
    }

    [Fact]
    public void Buying_stops_once_one_more_unit_costs_more_than_it_protects()
    {
        var hedging = new StressHedging(new StressGrid([-20, 0, 20], [0, 10]), [-1_500m, 0m, -1_500m, -1_250m, 0m, -1_250m], Spot);
        var protectingLess = Straddle(cost: 120) with { ChangesPerUnit = [150, 0, 150, 100, 0, 100] };

        hedging.With(protectingLess).ShouldBe(new StressHedge(protectingLess, 5m, 0m, 750m, 600m));
        new StressHedging(Grid, [-1_500m, 0m, -1_500m], Spot).With(Straddle(cost: 149, step: 4m)).OptionUnits.ShouldBe(8m);
    }

    [Fact]
    public void Several_units_are_paid_several_times()
    {
        var hedging = new StressHedging(Grid, [-1_500m, 0m, -1_500m], Spot);

        var hedge = hedging.With(Straddle(cost: 149));

        (hedge.OptionUnits, hedge.Cost, hedge.WorstLoss, hedge.WorstLossAndCost).ShouldBe((10m, 1_490m, 0m, 1_490m));
    }

    [Fact]
    public void Only_two_way_quotes_are_kept_the_closest_to_the_spot_first()
    {
        OptionOnTheScreen Quoted(double strike, double bid = 10, double ask = 12) => new(Guid.NewGuid(), strike, bid, ask, 1, 1);
        OptionOnTheScreen[] options = [Quoted(1_600), Quoted(700), Quoted(1_300, bid: 10, ask: 10), Quoted(1_000, bid: 0), Quoted(1_010, bid: double.NaN), Quoted(990, bid: 12, ask: 11), Quoted(1_020, ask: double.NaN)];

        OptionOnTheScreen.ClosestTo(Spot, options, 5).Select(option => option.Strike).ShouldBe([1_300, 700, 1_600]);
        OptionOnTheScreen.ClosestTo(Spot, options, 1).Select(option => option.Strike).ShouldBe([1_300]);
    }

    [Theory]
    [InlineData(8.9, 8)]
    [InlineData(1, 1)]
    [InlineData(0.9, 0)]
    [InlineData(-3, 0)]
    [InlineData(double.NaN, 0)]
    [InlineData(double.PositiveInfinity, 1_000_000)]
    public void The_size_shown_is_read_in_whole_contracts(double shown, int contracts)
    {
        var quoted = new OptionOnTheScreen(Guid.NewGuid(), 1_000, 10, 12, shown, 0);

        quoted.WholeBidContracts.ShouldBe(contracts);
        (quoted with { AskContracts = shown }).WholeAskContracts.ShouldBe(contracts);
    }

    [Theory]
    [InlineData(500, 200)]
    [InlineData(150, 150)]
    [InlineData(-500, 0)]
    public void An_option_is_sold_within_what_the_desk_holds_and_the_market_bids_for(int unitsHeld, int mostSold)
    {
        var quoted = new OptionOnTheScreen(Guid.NewGuid(), 1_000, 10, 13, 2.5, 4.5);

        var option = HedgingOption.Of(quoted, Expiry, 11, [5, 11, 31], 100m, unitsHeld).ShouldNotBeNull();

        option.ChangesPerUnit.ShouldBe([-6, 0, 20]);
        (option.OptionId, option.ExpiryDate, option.CostPerUnit, option.UnitStep, option.MostUnitsBought, option.MostUnitsSold).ShouldBe((quoted.OptionId, Expiry, 1.5, 100m, 400m, mostSold));
        HedgingOption.Of(quoted, Expiry, 11, [5, double.NaN, 31], 100m, unitsHeld).ShouldBeNull();
    }

    private static decimal LossWith(decimal[] held, StressGrid grid, double units) =>
        Math.Max(0m, held.Zip(grid.ListMoves(), (amount, move) => -(amount + (decimal)(units * Spot * move.SpotMoveInPercent / 100))).Max());
}
