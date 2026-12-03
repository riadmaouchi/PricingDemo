using Pricing.Contracts;

namespace Gateway.OptionChainStreaming;

public sealed record VenueHealthMessage(
    string Venue,
    double SpotPrice,
    long? SpotQuotedAtUnixMilliseconds,
    bool IsSpotFresh,
    long? OptionsQuotedAtUnixMilliseconds,
    int QuotedExpiries,
    bool AreOptionsFresh)
{
    public static VenueHealthMessage Of(VenueHealthLine line) =>
        new(
            line.Venue,
            double.IsFinite(line.SpotPrice) ? line.SpotPrice : 0,
            line.SpotQuotedAt?.ToUnixTimeMilliseconds(),
            line.IsSpotFresh,
            line.OptionsQuotedAt?.ToUnixTimeMilliseconds(),
            line.QuotedExpiries,
            line.AreOptionsFresh);
}
