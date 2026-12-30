using FsCheck.Xunit;

namespace Quoting.Entities.Tests;

public sealed class HedgeRouteTests
{
    private static readonly VenueOrderBook Kraken = new("kraken", 0.001m, [new(99m, 2m), new(98m, 10m)], [new(101m, 2m), new(102m, 10m)]);
    private static readonly VenueOrderBook Deribit = new("deribit", 0m, [new(98.95m, 1m), new(97m, 10m)], [new(101.05m, 1m), new(103m, 10m)]);

    [Fact]
    public void A_hedge_takes_the_cheapest_levels_of_every_book_fees_included()
    {
        var route = HedgeRoute.CheapestFor(HedgeSide.Buy, 4m, [Kraken, Deribit]);

        route.Shares.ShouldBe([new VenueShare("deribit", 1m, 101.05m, 0m), new VenueShare("kraken", 3m, 304m / 3m, 0.304m)]);
        route.Units.ShouldBe(4m);
        route.Fees.ShouldBe(0.304m);
        route.UnitsWithoutDepth.ShouldBe(0m);
        route.AveragePrice.ShouldNotBeNull().ShouldBe(405.05m / 4m, 1e-20m);
        route.CostAgainst(100m).ShouldBe(5.354m, 1e-20m);
    }

    [Fact]
    public void A_sale_takes_the_highest_bids_once_the_fee_is_paid()
    {
        var route = HedgeRoute.CheapestFor(HedgeSide.Sell, 2m, [Kraken, Deribit]);

        route.Shares.ShouldBe([new VenueShare("deribit", 1m, 98.95m, 0m), new VenueShare("kraken", 1m, 99m, 0.099m)]);
        route.CostAgainst(100m).ShouldBe(2.149m);
    }

    [Fact]
    public void No_level_beyond_the_limit_is_taken_and_one_at_the_limit_is()
    {
        HedgeRoute.CheapestFor(HedgeSide.Buy, 4m, [Kraken, Deribit], 101m).ShouldSatisfyAllConditions(
            route => route.Shares.ShouldBe([new VenueShare("kraken", 2m, 101m, 0.202m)]),
            route => route.UnitsWithoutDepth.ShouldBe(2m));
        HedgeRoute.CheapestFor(HedgeSide.Sell, 4m, [Kraken, Deribit], 99m).ShouldSatisfyAllConditions(
            route => route.Shares.ShouldBe([new VenueShare("kraken", 2m, 99m, 0.198m)]),
            route => route.UnitsWithoutDepth.ShouldBe(2m));
    }

    [Theory]
    [InlineData(100, true)]
    [InlineData(97.05, false)]
    [InlineData(103.5, false)]
    public void A_book_counts_only_when_both_its_sides_are_near_the_spot(double spot, bool isNear) =>
        new VenueOrderBook("kraken", 0m, [new(98m, 1m), new(99m, 1m)], [new(102m, 1m), new(101m, 1m)]).IsNear((decimal)spot).ShouldBe(isNear);

    [Fact]
    public void A_deep_book_is_near_by_its_best_prices_whatever_its_furthest_levels() =>
        new VenueOrderBook("kraken", 0m, [new(50m, 1m), new(99.5m, 1m)], [new(100.5m, 1m), new(200m, 1m)]).IsNear(100m).ShouldBeTrue();

    [Fact]
    public void A_book_exactly_two_percent_away_is_near_and_a_one_sided_book_never_is()
    {
        BookLevel[] atTheSpot = [new(100m, 1m)];

        new VenueOrderBook("kraken", 0m, [new(98m, 1m)], [new(102m, 1m)]).IsNear(100m).ShouldBeTrue();
        new VenueOrderBook("kraken", 0m, [new(97.99m, 1m)], atTheSpot).IsNear(100m).ShouldBeFalse();
        new VenueOrderBook("kraken", 0m, atTheSpot, [new(102.01m, 1m)]).IsNear(100m).ShouldBeFalse();
        new VenueOrderBook("kraken", 0m, [], atTheSpot).IsNear(100m).ShouldBeFalse();
        new VenueOrderBook("kraken", 0m, atTheSpot, []).IsNear(100m).ShouldBeFalse();
    }

    [Fact]
    public void A_book_in_tether_competes_and_pays_its_fee_at_the_price_of_tether_in_dollars()
    {
        var inTether = new VenueOrderBook("binance", 0.001m, [new(100m, 5m)], [new(101m, 5m)], "USDT");

        var inDollars = inTether.InDollarsAt(0.99m);

        (inTether.IsInDollars, inDollars.IsInDollars).ShouldBe((false, true));
        inDollars.Bids.ShouldBe([new BookLevel(99m, 5m)]);
        inDollars.Asks.ShouldBe([new BookLevel(99.99m, 5m)]);
        HedgeRoute.CheapestFor(HedgeSide.Buy, 1m, [Kraken, inDollars]).Shares.ShouldBe([new VenueShare("binance", 1m, 99.99m, 0.09999m)]);
    }

    [Fact]
    public void What_no_book_can_fill_is_told()
    {
        HedgeRoute.CheapestFor(HedgeSide.Buy, 30m, [Kraken, Deribit]).UnitsWithoutDepth.ShouldBe(7m);

        var nothing = HedgeRoute.CheapestFor(HedgeSide.Buy, 5m, []);
        nothing.UnitsWithoutDepth.ShouldBe(5m);
        nothing.AveragePrice.ShouldBeNull();
        nothing.CostAgainst(100m).ShouldBe(0m);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public void Nothing_to_hedge_takes_nothing(int units)
    {
        var route = HedgeRoute.CheapestFor(HedgeSide.Buy, units, [Kraken]);

        route.Shares.ShouldBeEmpty();
        route.UnitsWithoutDepth.ShouldBe(0m);
    }

    [Fact]
    public void Levels_without_a_price_or_a_quantity_are_left_out()
    {
        var broken = new VenueOrderBook("broken", 0m, [], [new(0m, 5m), new(50m, 0m), new(110m, 1m)]);
        var empty = new VenueOrderBook("empty", 0m, [], [new(50m, 0m)]);

        HedgeRoute.CheapestFor(HedgeSide.Buy, 2m, [broken, empty]).ShouldSatisfyAllConditions(
            route => route.Shares.ShouldBe([new VenueShare("broken", 1m, 110m, 0m)]),
            route => route.UnitsWithoutDepth.ShouldBe(1m));
    }

    [Property]
    public bool Splitting_never_costs_more_than_the_best_single_book(byte wanted, (byte Price, byte Units)[] first, (byte Price, byte Units)[] second, bool buys)
    {
        var side = buys ? HedgeSide.Buy : HedgeSide.Sell;
        VenueOrderBook[] books = [BookOf("first", 0.002m, first), BookOf("second", 0.0005m, second)];
        var split = HedgeRoute.CheapestFor(side, wanted, books);

        return split.Units + split.UnitsWithoutDepth == wanted
            && books
                .Select(book => HedgeRoute.CheapestFor(side, wanted, [book]))
                .Where(alone => alone.UnitsWithoutDepth == 0m)
                .All(alone => split.UnitsWithoutDepth == 0m && split.CostAgainst(100m) <= alone.CostAgainst(100m) + 1e-12m);
    }

    private static VenueOrderBook BookOf(string venue, decimal fee, (byte Price, byte Units)[] levels)
    {
        BookLevel[] book = [.. levels.Select(level => new BookLevel(100m + level.Price, level.Units))];
        return new VenueOrderBook(venue, fee, book, book);
    }

    [Fact]
    public void A_hedge_worked_in_slices_takes_the_best_levels_each_time_and_costs_less_than_at_once()
    {
        HedgeCost.Of(HedgeSide.Buy, 4m, 4, [Kraken, Deribit], 100m).ShouldSatisfyAllConditions(
            cost => cost.AtOnce.ShouldNotBeNull().ShouldBe(5.354m, 1e-20m),
            cost => cost.OverTime.ShouldBe(4.2m));
        HedgeCost.Of(HedgeSide.Sell, 2m, 2, [Kraken, Deribit], 100m).ShouldBe(new HedgeCost(2.149m, 2.1m));
    }

    [Fact]
    public void A_hedge_the_books_cannot_take_has_no_cost_at_once_but_has_one_in_slices()
    {
        HedgeCost.Of(HedgeSide.Buy, 24m, 24, [Kraken, Deribit], 100m).ShouldBe(new HedgeCost(null, 25.2m));
        HedgeCost.Of(HedgeSide.Buy, 1m, 0, [Kraken, Deribit], 100m).ShouldBe(new HedgeCost(1.05m, 1.05m));
        HedgeCost.Of(HedgeSide.Buy, 1m, 3, [], 100m).ShouldBe(new HedgeCost(null, null));
        HedgeCost.Of(HedgeSide.Buy, 0m, 3, [Kraken], 100m).ShouldBe(new HedgeCost(null, null));
    }
}
