namespace Pricing.Contracts;

[GenerateSerializer]
[Immutable]
[Alias("Pricing.StablecoinPegReading")]
public sealed record StablecoinPegReading(
    [property: Id(0)] string Token,
    [property: Id(1)] string ReferenceCurrency,
    [property: Id(2)] double? PriceInReference,
    [property: Id(3)] double? Deviation,
    [property: Id(4)] DateTimeOffset? QuotedAt,
    [property: Id(5)] string Status);
