namespace Quoting.Entities.Tests;

public sealed class NearExpiryWatchTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 28, 8, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly InTwoDays = new(2026, 12, 30);
    private static readonly NearExpiryWatch Watch = NearExpiryWatch.Default;
    private static readonly Guid Straddle = Guid.NewGuid();
    private static readonly Guid Future = Guid.NewGuid();
    private static readonly Guid NeverValued = Guid.NewGuid();

    private static StressedChain Holding(string underlyingSymbol, DateOnly expiryDate, params HeldUnits[] units) =>
        new(new ChainGreeks(underlyingSymbol, expiryDate, 0m, 0m), units);

    private static NearExpiryLoss? LargestOf(params StressedChain[] chains) =>
        Watch.LargestOf(chains, ChangesOf, (_, expiryDate) => new DateTimeOffset(expiryDate.ToDateTime(new TimeOnly(8, 0)), TimeSpan.Zero), Now);

    private static double[]? ChangesOf(string underlyingSymbol, HeldUnits held)
    {
        var changesByInstrument = new Dictionary<Guid, Func<double, double>> { [Straddle] = spotMove => (100 * Math.Abs(spotMove)) + (20 * spotMove), [Future] = spotMove => 50 * spotMove };
        return changesByInstrument.TryGetValue(held.InstrumentId, out var change)
            ? [.. StressGrid.Default.ListMoves().Select(move => change(move.SpotMoveInPercent) + (1_000 * move.VolatilityMoveInPoints))]
            : null;
    }

    [Fact]
    public void Options_sold_near_their_expiry_lose_on_a_move_either_way_once_their_delta_is_hedged() =>
        LargestOf(Holding("BTC", InTwoDays, new HeldUnits(Straddle, -3m), new HeldUnits(Future, 7m), new HeldUnits(NeverValued, -9m)))
            .ShouldBe(new NearExpiryLoss("BTC", InTwoDays, 1_500m));

    [Fact]
    public void The_expiry_that_would_lose_the_most_is_named() =>
        LargestOf(
            Holding("BTC", InTwoDays, new HeldUnits(Straddle, -3m)),
            Holding("ETH", InTwoDays.AddDays(-1), new HeldUnits(Straddle, -4m)),
            Holding("SOL", InTwoDays, new HeldUnits(Straddle, -1m)))
            .ShouldBe(new NearExpiryLoss("ETH", InTwoDays.AddDays(-1), 2_000m));

    [Fact]
    public void Nothing_is_named_for_a_distant_expiry_options_bought_a_plain_delta_or_units_that_are_unknown()
    {
        LargestOf(Holding("BTC", InTwoDays.AddDays(1), new HeldUnits(Straddle, -3m))).ShouldBeNull();
        LargestOf(Holding("BTC", InTwoDays, new HeldUnits(Straddle, 3m))).ShouldBeNull();
        LargestOf(Holding("BTC", InTwoDays, new HeldUnits(Future, -3m))).ShouldBeNull();
        LargestOf(new StressedChain(new ChainGreeks("BTC", InTwoDays, 1m, 1m), null)).ShouldBeNull();
        LargestOf().ShouldBeNull();
    }

    [Fact]
    public void The_desk_watches_the_last_two_days_and_warns_at_a_hundred_thousand_dollars() =>
        NearExpiryWatch.Default.ShouldBe(new NearExpiryWatch(TimeSpan.FromHours(48), 100_000m));
}
