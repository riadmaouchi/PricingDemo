using Gateway.OptionChainStreaming;
using Pricing.Contracts;

namespace Gateway.Tests;

public sealed class VenueHealthMessageTests
{
    [Fact]
    public void A_venue_health_line_reaches_the_desk_with_unix_times_and_no_spot_as_zero()
    {
        var quotedAt = new DateTimeOffset(2026, 11, 27, 18, 0, 0, TimeSpan.Zero);

        VenueHealthMessage.Of(new VenueHealthLine("okx", 60_010, quotedAt, true, quotedAt.AddSeconds(-5), 2, true))
            .ShouldBe(new VenueHealthMessage("okx", 60_010, quotedAt.ToUnixTimeMilliseconds(), true, quotedAt.AddSeconds(-5).ToUnixTimeMilliseconds(), 2, true));
        VenueHealthMessage.Of(new VenueHealthLine("deribit", double.NaN, null, false, null, 0, false))
            .ShouldBe(new VenueHealthMessage("deribit", 0, null, false, null, 0, false));
    }
}
