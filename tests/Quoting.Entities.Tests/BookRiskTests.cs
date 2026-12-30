namespace Quoting.Entities.Tests;

public sealed class BookRiskTests
{
    private static readonly DateOnly Christmas = new(2026, 12, 25);
    private static readonly StressGrid Grid = new([-10, -5, 0, 5], [0, 25]);
    private static readonly HeldUnits Straddle = new(new Guid("00000000-0000-0000-0000-000000000001"), 2m);
    private static readonly HeldUnits Unknown = new(new Guid("00000000-0000-0000-0000-000000000002"), 1m);

    private static StressedChain Holding(string underlyingSymbol, HeldUnits held, decimal dollarDelta = 0m) => new(new ChainGreeks(underlyingSymbol, Christmas, dollarDelta, 0m), [held]);

    private static IReadOnlyList<double>? ChangesOf(string underlyingSymbol, HeldUnits held) =>
        held.InstrumentId == Unknown.InstrumentId ? null : [-300, -100, 0, 40, -900, 7, 7, 7];

    [Fact]
    public void A_book_is_told_by_its_worst_loss_and_by_what_five_percent_either_way_leaves_once_the_delta_is_hedged()
    {
        var stress = DeskStress.Of(Grid, [Holding("BTC", Straddle), Holding("ETH", Straddle)], ChangesOf);

        BookRisk.Of(stress, "BTC").ShouldBe(new BookRisk(3_600m, -60m, false));
    }

    [Fact]
    public void A_delta_alone_loses_nothing_once_hedged_and_a_chain_not_revalued_makes_the_risk_an_estimate()
    {
        var stress = DeskStress.Of(Grid, [Holding("BTC", Unknown, 20_000m)], ChangesOf);

        BookRisk.Of(stress, "BTC").ShouldBe(new BookRisk(2_000m, 0m, true));
    }

    [Fact]
    public void An_underlying_the_desk_does_not_hold_moves_nothing()
    {
        BookRisk.Of(DeskStress.Of(Grid, [Holding("ETH", Straddle)], ChangesOf), "BTC").ShouldBe(new BookRisk(1_800m, 0m, false));
        BookRisk.Of(DeskStress.Of(Grid, [], ChangesOf), "BTC").ShouldBe(new BookRisk(0m, 0m, false));
    }
}
