namespace Pricing.Contracts;

[GenerateSerializer]
[Immutable]
[Alias("Pricing.TradedSecondReading")]
public sealed record TradedSecondReading(
    [property: Id(0)] string Venue,
    [property: Id(1)] DateTimeOffset StartsAt,
    [property: Id(2)] double Volume,
    [property: Id(3)] double Low,
    [property: Id(4)] double High,
    [property: Id(5)] double VolumeWeightedPrice,
    [property: Id(6)] int TradeCount);
