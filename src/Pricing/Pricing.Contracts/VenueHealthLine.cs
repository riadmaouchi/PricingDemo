namespace Pricing.Contracts;

[GenerateSerializer]
[Immutable]
[Alias("Pricing.VenueHealthLine")]
public sealed record VenueHealthLine(
    [property: Id(0)] string Venue,
    [property: Id(1)] double SpotPrice,
    [property: Id(2)] DateTimeOffset? SpotQuotedAt,
    [property: Id(3)] bool IsSpotFresh,
    [property: Id(4)] DateTimeOffset? OptionsQuotedAt,
    [property: Id(5)] int QuotedExpiries,
    [property: Id(6)] bool AreOptionsFresh);
