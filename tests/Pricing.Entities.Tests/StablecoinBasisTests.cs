using FsCheck;
using FsCheck.Fluent;

namespace Pricing.Entities.Tests;

public sealed class StablecoinBasisTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 19, 10, 0, 0, TimeSpan.Zero);

    private static CompositeSpot SpotWith(params VenueSpotQuote[] quotes)
    {
        var spot = new CompositeSpot(TimeSpan.FromSeconds(10));
        foreach (var quote in quotes)
        {
            spot.Record(quote);
        }

        return spot;
    }

    [Fact]
    public void Venues_quoting_in_tether_are_converted_to_dollars_before_the_median()
    {
        var spot = SpotWith(new VenueSpotQuote("binance", 60_000, Now), new VenueSpotQuote("bybit", 60_000, Now), new VenueSpotQuote("coinbase", 60_120, Now));
        spot.ApplyBasis(new StablecoinBasis(1.002, Now));

        spot.IndexAt(Now)!.Value.Price.ShouldBe(60_120, 1e-6);
        spot.LastDepeggedVenueCount.ShouldBe(0);
    }

    [Fact]
    public void A_depegged_tether_sets_its_venues_aside_and_the_dollar_venues_make_the_spot()
    {
        var spot = SpotWith(new VenueSpotQuote("binance", 58_000, Now), new VenueSpotQuote("bybit", 58_010, Now), new VenueSpotQuote("coinbase", 60_000, Now));
        spot.ApplyBasis(new StablecoinBasis(0.97, Now));

        spot.IndexAt(Now).ShouldBe(new SpotQuote(60_000, Now));
        (spot.LastDepeggedVenueCount, spot.LastContributorCount).ShouldBe((2, 1));
    }

    [Fact]
    public void Without_a_fresh_basis_tether_counts_as_a_dollar_as_before_and_an_older_basis_never_replaces_a_newer_one()
    {
        var spot = SpotWith(new VenueSpotQuote("binance", 60_000, Now), new VenueSpotQuote("coinbase", 60_100, Now));
        spot.IndexAt(Now)!.Value.Price.ShouldBe(60_050);

        spot.ApplyBasis(new StablecoinBasis(0.9, Now - StablecoinBasis.Staleness - TimeSpan.FromSeconds(1)));
        spot.IndexAt(Now)!.Value.Price.ShouldBe(60_050);

        spot.ApplyBasis(new StablecoinBasis(1.001, Now));
        spot.ApplyBasis(new StablecoinBasis(0.9, Now.AddSeconds(-1)));
        spot.Basis!.Value.DollarsPerToken.ShouldBe(1.001);
        new StablecoinBasis(double.NaN, Now).IsFreshAt(Now).ShouldBeFalse();
    }

    [Fact]
    public void Within_the_peg_a_tether_venue_always_counts_its_price_times_the_basis()
    {
        Prop.ForAll(
            Gen.Choose(-49, 49).ToArbitrary(),
            Gen.Choose(50_000, 70_000).ToArbitrary(),
            (basisPoints, price) =>
            {
                var basis = 1 + (basisPoints / 10_000.0);
                var spot = SpotWith(new VenueSpotQuote("binance", price, Now));
                spot.ApplyBasis(new StablecoinBasis(basis, Now));
                return Math.Abs(spot.IndexAt(Now)!.Value.Price - (price * basis)) < 1e-6;
            }).QuickCheckThrowOnFailure();
    }
}
