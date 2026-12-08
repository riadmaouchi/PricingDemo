using MarketData.Entities;

namespace MarketData.Tests;

public sealed class VenueForwardTests
{
    [Fact]
    public void A_forward_is_kept_only_when_the_venue_quotes_both_a_positive_price_and_a_positive_index()
    {
        VenueForward.Of(60_300.5m, 60_000m, isFuturesPrice: true).ShouldBe(new VenueForward(60_300.5m, 60_000m, IsFuturesPrice: true));
        VenueForward.Of(60_010m, 60_000m, isFuturesPrice: false).ShouldBe(new VenueForward(60_010m, 60_000m, IsFuturesPrice: false));
        VenueForward.Of(null, 60_000m, isFuturesPrice: true).ShouldBeNull();
        VenueForward.Of(60_300m, null, isFuturesPrice: true).ShouldBeNull();
        VenueForward.Of(0m, 60_000m, isFuturesPrice: true).ShouldBeNull();
        VenueForward.Of(60_300m, 0m, isFuturesPrice: true).ShouldBeNull();
        VenueForward.Of(-1m, 60_000m, isFuturesPrice: true).ShouldBeNull();
        VenueForward.Of(60_300m, -1m, isFuturesPrice: true).ShouldBeNull();
    }

    [Fact]
    public void A_forward_is_usable_only_with_a_positive_price_and_a_positive_index()
    {
        new VenueForward(60_300m, 60_000m, IsFuturesPrice: true).IsUsable.ShouldBeTrue();
        new VenueForward(0m, 60_000m, IsFuturesPrice: true).IsUsable.ShouldBeFalse();
        new VenueForward(60_300m, 0m, IsFuturesPrice: true).IsUsable.ShouldBeFalse();
        new VenueForward(-1m, 60_000m, IsFuturesPrice: true).IsUsable.ShouldBeFalse();
    }
}
