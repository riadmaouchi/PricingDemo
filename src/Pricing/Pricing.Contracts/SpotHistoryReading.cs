namespace Pricing.Contracts;

[GenerateSerializer]
[Immutable]
[Alias("Pricing.SpotHistoryReading")]
public sealed record SpotHistoryReading(
    [property: Id(0)] DateTimeOffset[] SampledAt,
    [property: Id(1)] double[] Prices,
    [property: Id(2)] double? PriceADayBefore,
    [property: Id(3)] double? Spot = null);
