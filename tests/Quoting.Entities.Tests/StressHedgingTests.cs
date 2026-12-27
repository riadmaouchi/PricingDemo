using FsCheck.Xunit;

namespace Quoting.Entities.Tests;

public sealed class StressHedgingTests
{
    private const double Spot = 1_000;
    private static readonly DateOnly Expiry = new(2027, 1, 29);
    private static readonly StressGrid Grid = new([-20, 0, 20], [0]);

    private static HedgingOption Straddle(double cost = 1, decimal step = 1m, decimal most = 100m, decimal held = 0m) =>
        new(Guid.NewGuid(), Expiry, [150, 0, 150], cost, step, most, held);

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
        losingOnTheCalm.With(losingWhenCalm with { UnitsHeld = 3m }).OptionUnits.ShouldBe(-3m);
        losingOnTheCalm.With(losingWhenCalm with { UnitsHeld = 30m }).OptionUnits.ShouldBe(-9m);
        losingOnTheCalm.With(losingWhenCalm with { UnitsHeld = -3m }).OptionUnits.ShouldBe(0m);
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
        var exactly = Straddle(most: units, held: 0m) with { UnitStep = Math.Max(1m, units), CostPerUnit = 0 };

        return hedging.With(Straddle(most: 255m)).WorstLossAndCost <= hedging.With(exactly).WorstLoss + units + 0.01m;
    }
}
