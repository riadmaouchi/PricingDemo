namespace Pricing.Entities.Tests;

public sealed class CompositeSpotTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 26, 22, 0, 0, TimeSpan.Zero);

    private static CompositeSpot Spot() => new(TimeSpan.FromSeconds(10));

    [Fact]
    public void The_index_is_the_median_of_the_fresh_venue_quotes()
    {
        var spot = Spot();
        spot.Record(new VenueSpotQuote("binance", 60_000, Now));
        spot.Record(new VenueSpotQuote("coinbase", 60_100, Now.AddMilliseconds(5)));
        spot.Record(new VenueSpotQuote("kraken", 59_900, Now.AddMilliseconds(3)));
        spot.Record(new VenueSpotQuote("bitstamp", 70_000, Now.AddSeconds(-20)));

        spot.IndexAt(Now.AddSeconds(1)).ShouldBe(new SpotQuote(60_000, Now.AddMilliseconds(5)));
        spot.LastContributorCount.ShouldBe(3);
    }

    [Fact]
    public void An_even_number_of_venues_averages_the_two_middle_prices()
    {
        var spot = Spot();
        spot.Record(new VenueSpotQuote("binance", 60_000, Now));
        spot.Record(new VenueSpotQuote("coinbase", 60_100, Now));

        spot.IndexAt(Now)!.Value.Price.ShouldBe(60_050);
    }

    [Fact]
    public void The_same_venue_tick_delivered_by_both_feeders_counts_once()
    {
        var spot = Spot();
        var tick = new VenueSpotQuote("binance", 60_000, Now);

        spot.Record(tick).ShouldBeTrue();
        spot.Record(tick).ShouldBeFalse();
        spot.VenueCount.ShouldBe(1);
    }

    [Fact]
    public void A_tick_older_than_the_one_already_kept_is_ignored()
    {
        var spot = Spot();
        spot.Record(new VenueSpotQuote("binance", 60_100, Now.AddMilliseconds(10)));

        spot.Record(new VenueSpotQuote("binance", 60_000, Now)).ShouldBeFalse();

        spot.IndexAt(Now.AddSeconds(1))!.Value.Price.ShouldBe(60_100);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-1.0)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void A_meaningless_price_is_ignored(double price) =>
        Spot().Record(new VenueSpotQuote("binance", price, Now)).ShouldBeFalse();

    [Fact]
    public void Without_a_fresh_quote_there_is_no_index()
    {
        var spot = Spot();
        spot.IndexAt(Now).ShouldBeNull();

        spot.Record(new VenueSpotQuote("binance", 60_000, Now));

        spot.IndexAt(Now.AddSeconds(10)).ShouldNotBeNull();
        spot.IndexAt(Now.AddSeconds(10).AddTicks(1)).ShouldBeNull();
    }

    [Fact]
    public void Two_feeders_interleaving_the_same_ticks_give_the_same_index_as_one_feeder()
    {
        VenueSpotQuote[] ticks =
        [
            new("binance", 60_000, Now), new("coinbase", 60_050, Now.AddMilliseconds(2)),
            new("binance", 60_010, Now.AddMilliseconds(4)), new("kraken", 59_990, Now.AddMilliseconds(6)),
        ];
        var oneFeeder = Spot();
        var twoFeeders = Spot();
        foreach (var tick in ticks)
        {
            oneFeeder.Record(tick);
        }

        foreach (var tick in new[] { ticks[0], ticks[1], ticks[0], ticks[2], ticks[1], ticks[3], ticks[2], ticks[3] })
        {
            twoFeeders.Record(tick);
        }

        twoFeeders.IndexAt(Now.AddSeconds(1)).ShouldBe(oneFeeder.IndexAt(Now.AddSeconds(1)));
    }

    [Fact]
    public void A_quote_stamped_in_the_future_is_refused_so_it_cannot_hide_the_real_quotes_of_its_venue()
    {
        var spot = new CompositeSpot(TimeSpan.FromSeconds(10));

        spot.Record(new VenueSpotQuote("binance", 99_000, Now.AddMinutes(5)), receivedAt: Now).ShouldBeFalse();
        spot.Record(new VenueSpotQuote("binance", 60_000, Now.AddSeconds(1)), receivedAt: Now).ShouldBeTrue();
        spot.Record(new VenueSpotQuote("coinbase", 60_010, Now), receivedAt: Now).ShouldBeTrue();

        spot.IndexAt(Now.AddSeconds(1))!.Value.Price.ShouldBe(60_005);
    }

    [Fact]
    public void One_fresh_venue_is_not_enough_once_several_venues_are_known()
    {
        var spot = new CompositeSpot(TimeSpan.FromSeconds(10));
        spot.Record(new VenueSpotQuote("binance", 60_000, Now));
        spot.IndexAt(Now)!.Value.Price.ShouldBe(60_000);

        spot.Record(new VenueSpotQuote("coinbase", 60_010, Now.AddSeconds(-30)));

        spot.IndexAt(Now).ShouldBeNull();
        spot.LastContributorCount.ShouldBe(1);
    }

    [Fact]
    public void A_venue_two_percent_away_from_the_median_of_the_others_is_set_aside()
    {
        var spot = new CompositeSpot(TimeSpan.FromSeconds(10));
        spot.Record(new VenueSpotQuote("binance", 60_000, Now));
        spot.Record(new VenueSpotQuote("coinbase", 60_100, Now));
        spot.Record(new VenueSpotQuote("kraken", 59_900, Now));
        spot.Record(new VenueSpotQuote("bitstamp", 62_000, Now));

        spot.IndexAt(Now)!.Value.Price.ShouldBe(60_000);
        spot.LastContributorCount.ShouldBe(3);
    }

    [Theory]
    [InlineData(61_100.0, 60_550.0)]
    [InlineData(61_300.0, null)]
    public void Two_venues_more_than_two_percent_apart_make_no_spot(double secondPrice, double? composite)
    {
        var spot = new CompositeSpot(TimeSpan.FromSeconds(10));
        spot.Record(new VenueSpotQuote("binance", 60_000, Now));
        spot.Record(new VenueSpotQuote("coinbase", secondPrice, Now));

        spot.IndexAt(Now)?.Price.ShouldBe(composite!.Value);
        (spot.IndexAt(Now) is null).ShouldBe(composite is null);
    }

    [Fact]
    public void A_price_in_tether_is_worth_the_tether_basis_in_dollars_nothing_once_depegged_and_a_dollar_without_a_fresh_basis()
    {
        var now = new DateTimeOffset(2026, 12, 23, 10, 0, 0, TimeSpan.Zero);
        var spot = new CompositeSpot(TimeSpan.FromSeconds(5));

        spot.DollarsPerPriceOf("binance", now).ShouldBe(1);
        spot.ApplyBasis(new StablecoinBasis(0.998, now));
        spot.DollarsPerPriceOf("binance", now).ShouldBe(0.998);
        spot.DollarsPerPriceOf("coinbase", now).ShouldBe(1);
        spot.DollarsPerPriceOf("binance", now + StablecoinBasis.Staleness + TimeSpan.FromSeconds(1)).ShouldBe(1);
        spot.ApplyBasis(new StablecoinBasis(0.99, now.AddSeconds(1)));
        spot.DollarsPerPriceOf("binance", now.AddSeconds(1)).ShouldBeNull();
        spot.DollarsPerPriceOf("coinbase", now.AddSeconds(1)).ShouldBe(1);
    }
}
