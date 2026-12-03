namespace Pricing.Entities.Tests;

public sealed class VenueHealthBoardTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 18, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan SpotThreshold = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan OptionThreshold = TimeSpan.FromMinutes(2);

    [Fact]
    public void Each_venue_shows_its_latest_spot_and_its_latest_option_quote_with_their_freshness()
    {
        var health = VenueHealthBoard.Of(
            [new VenueSpotQuote("okx", 60_010, Now.AddSeconds(-3)), new VenueSpotQuote("kraken", 60_020, Now.AddSeconds(-30))],
            [
                new VenueChainQuotedAt("okx", new DateOnly(2026, 12, 25), Now.AddSeconds(-20)),
                new VenueChainQuotedAt("okx", new DateOnly(2027, 1, 29), Now.AddSeconds(-5)),
                new VenueChainQuotedAt("deribit", new DateOnly(2026, 12, 25), Now.AddMinutes(-5)),
            ],
            Now,
            SpotThreshold,
            OptionThreshold);

        health.Select(venue => venue.Venue).ShouldBe(["deribit", "kraken", "okx"]);
        health[0].ShouldBe(new VenueHealth("deribit", double.NaN, null, false, Now.AddMinutes(-5), 1, false));
        health[1].ShouldBe(new VenueHealth("kraken", 60_020, Now.AddSeconds(-30), false, null, 0, false));
        health[2].ShouldBe(new VenueHealth("okx", 60_010, Now.AddSeconds(-3), true, Now.AddSeconds(-5), 2, true));
    }

    [Fact]
    public void A_quote_exactly_at_the_threshold_is_still_fresh()
    {
        var health = VenueHealthBoard.Of(
            [new VenueSpotQuote("bybit", 60_000, Now - SpotThreshold)],
            [new VenueChainQuotedAt("bybit", new DateOnly(2026, 12, 25), Now - OptionThreshold), new VenueChainQuotedAt("bybit", new DateOnly(2026, 12, 25), Now.AddMinutes(-9))],
            Now,
            SpotThreshold,
            OptionThreshold).ShouldHaveSingleItem();

        (health.IsSpotFresh, health.AreOptionsFresh, health.QuotedExpiries).ShouldBe((true, true, 1));
    }

    [Fact]
    public void Nobody_quoting_shows_no_venue() =>
        VenueHealthBoard.Of([], [], Now, SpotThreshold, OptionThreshold).ShouldBeEmpty();
}
