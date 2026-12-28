using FsCheck.Xunit;

namespace Pricing.Entities.Tests;

public sealed class OptionRouteTests
{
    private static OptionVenueOffer Offer(string venue, double price, double amount, decimal step = 0.1m, double fee = 0) => new(venue, price, amount, step, ["USDC"], fee);

    [Fact]
    public void A_purchase_takes_the_cheapest_asks_once_the_fee_is_paid()
    {
        var route = OptionRoute.CheapestFor(true, 3m, [Offer("okx", 100, 2, fee: 3), Offer("deribit", 101, 2, fee: 1), Offer("bybit", 110, 9)]);

        route.Shares.Select(share => (share.Venue, share.Quantity, share.FeesInDollars)).ShouldBe([("deribit", 2m, 2), ("okx", 1m, 3)]);
        (route.Quantity, route.QuantityWithoutVenue, route.FeesInDollars, route.CostInDollars).ShouldBe((3m, 0m, 5, 307));
        route.AveragePrice.ShouldNotBeNull().ShouldBe(302 / 3d, 1e-9);
    }

    [Fact]
    public void A_sale_takes_the_highest_bids_once_the_fee_is_paid()
    {
        var route = OptionRoute.CheapestFor(false, 1m, [Offer("okx", 100, 2, fee: 3), Offer("deribit", 99, 2, fee: 1)]);

        route.Shares.ShouldHaveSingleItem().Venue.ShouldBe("deribit");
        route.CostInDollars.ShouldBe(-98);
    }

    [Fact]
    public void Each_venue_takes_whole_steps_of_its_own_and_the_rest_is_told()
    {
        var route = OptionRoute.CheapestFor(true, 2.75m, [Offer("bybit", 100, 1.29, 0.5m), Offer("okx", 101, 1.5, 0.01m), Offer("binance", 102, 9, 1)]);

        route.Shares.Select(share => (share.Venue, share.Quantity)).ShouldBe([("bybit", 1m), ("okx", 1.5m)]);
        route.QuantityWithoutVenue.ShouldBe(0.25m);
    }

    [Theory]
    [InlineData(0, 1, 1, 0)]
    [InlineData(double.NaN, 1, 1, 0)]
    [InlineData(1, 0, 1, 0)]
    [InlineData(1, double.NaN, 1, 0)]
    [InlineData(1, 1, 0, 0)]
    [InlineData(1, 1, 1, double.NaN)]
    public void A_venue_without_a_price_a_size_a_step_or_a_fee_is_left_out(double price, double amount, double step, double fee)
    {
        var route = OptionRoute.CheapestFor(true, 1m, [Offer("okx", price, amount, (decimal)step, fee)]);

        (route.Shares.Count, route.QuantityWithoutVenue, route.AveragePrice).ShouldBe((0, 1m, null));
    }

    [Fact]
    public void The_best_single_venue_is_the_cheapest_of_those_that_take_the_whole_quantity()
    {
        OptionVenueOffer[] offers = [Offer("okx", 100, 1), Offer("bybit", 105, 5), Offer("deribit", 104, 5, fee: 2)];

        OptionRoute.BestSingleVenueFor(true, 2m, offers).ShouldNotBeNull().Shares.ShouldHaveSingleItem().Venue.ShouldBe("bybit");
        OptionRoute.BestSingleVenueFor(false, 2m, offers).ShouldNotBeNull().Shares.ShouldHaveSingleItem().Venue.ShouldBe("bybit");
        OptionRoute.BestSingleVenueFor(true, 9m, offers).ShouldBeNull();
        OptionRoute.CheapestFor(true, -1m, offers).QuantityWithoutVenue.ShouldBe(0m);
    }

    [Property]
    public bool A_route_never_takes_more_than_asked_nor_than_a_venue_shows(byte wanted, (byte Price, byte Amount)[] venues)
    {
        OptionVenueOffer[] offers = [.. venues.Select((venue, index) => Offer($"venue {index}", venue.Price, venue.Amount, 0.5m))];

        var route = OptionRoute.CheapestFor(true, wanted / 4m, offers);

        return route.Quantity + route.QuantityWithoutVenue == wanted / 4m
            && route.Shares.All(share => (double)share.Quantity <= offers.Single(offer => offer.Venue == share.Venue).Amount);
    }
}
