namespace Quoting.Entities.Tests;

public sealed class SimulatedMarketDepthTests
{
    [Fact]
    public void A_simulated_book_surrounds_the_spot_and_deepens_away_from_it()
    {
        var book = SimulatedMarketDepth.Around(50_000m, "OKX", 0.001m);

        (book.Venue, book.TakerFee, book.IsInDollars, book.IsNear(50_000m)).ShouldBe(("OKX", 0.001m, true, true));
        (book.Bids.Count, book.Asks.Count).ShouldBe((SimulatedMarketDepth.Levels, SimulatedMarketDepth.Levels));
        book.Bids.Take(3).ShouldBe([new BookLevel(49_995m, 0.2m), new BookLevel(49_985m, 0.4m), new BookLevel(49_975m, 0.8m)]);
        book.Asks.Take(3).ShouldBe([new BookLevel(50_005m, 0.2m), new BookLevel(50_015m, 0.4m), new BookLevel(50_025m, 0.8m)]);
        book.Asks[^1].ShouldBe(new BookLevel(50_075m, 25.6m));
    }

    [Fact]
    public void A_hedge_beyond_the_first_level_is_shared_by_the_venues_with_the_lowest_fees()
    {
        var route = HedgeRoute.CheapestFor(HedgeSide.Buy, 1m, [SimulatedMarketDepth.Around(50_000m, "Kraken", 0.008m), SimulatedMarketDepth.Around(50_000m, "OKX", 0.001m), SimulatedMarketDepth.Around(50_000m, "Binance", 0.001m)]);

        route.UnitsWithoutDepth.ShouldBe(0m);
        route.Shares.Select(share => share.Venue).ShouldBe(["OKX", "Binance"]);
    }
}
