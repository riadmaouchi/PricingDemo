namespace Pricing.Contracts;

[GenerateSerializer]
[Immutable]
[Alias("Pricing.CompositeSpotReading")]
public sealed record CompositeSpotReading(
    [property: Id(0)] double Price,
    [property: Id(1)] DateTimeOffset QuotedAt);
