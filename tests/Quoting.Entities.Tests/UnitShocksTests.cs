namespace Quoting.Entities.Tests;

public sealed class UnitShocksTests
{
    private static readonly Guid Call = Guid.NewGuid();
    private static readonly DateOnly Expiry = new(2027, 1, 29);
    private static readonly StressGrid Grid = new([-10, 10], [0]);

    private readonly UnitShocks shocks = new();

    private IReadOnlyList<decimal> ProfitAndLoss() =>
        DeskStress.Of(Grid, [new StressedChain(new ChainGreeks("BTC", Expiry, 1_000m, 0m), [new HeldUnits(Call, -2m)])], shocks.ChangesOf).SumProfitAndLoss();

    [Fact]
    public void An_option_is_revalued_with_the_last_changes_learnt_for_it()
    {
        shocks.Learn("BTC", Call, [1, 1]);
        shocks.Learn("BTC", Call, [-30, 50]);

        ProfitAndLoss().ShouldBe([60m, -100m]);
    }

    [Theory]
    [InlineData(new[] { -30.0 })]
    [InlineData(new[] { -30.0, double.NaN })]
    public void Changes_that_do_not_cover_every_move_leave_the_estimate_of_the_greeks(double[] unusable)
    {
        shocks.Learn("BTC", Call, unusable);

        ProfitAndLoss().ShouldBe([-100m, 100m]);
    }

    [Fact]
    public void Only_the_instruments_still_held_are_kept_and_the_underlyings_are_told_apart()
    {
        shocks.Learn("BTC", HeldUnits.Underlying, [1, 2]);
        shocks.Learn("ETH", HeldUnits.Underlying, [3, 4]);

        shocks.KeepOnly([("ETH", HeldUnits.Underlying)]);

        shocks.ChangesOf("ETH", new HeldUnits(HeldUnits.Underlying, 1m)).ShouldBe([3, 4]);
        shocks.ChangesOf("BTC", new HeldUnits(HeldUnits.Underlying, 1m)).ShouldBeNull();
    }
}
