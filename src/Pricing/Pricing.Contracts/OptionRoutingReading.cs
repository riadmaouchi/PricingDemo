namespace Pricing.Contracts;

[GenerateSerializer]
[Immutable]
[Alias("Pricing.OptionRoutingReading")]
public sealed record OptionRoutingReading(
    [property: Id(0)] OptionRouteReading Route,
    [property: Id(1)] OptionRouteReading? BestSingleVenue,
    [property: Id(2)] double? SavedInDollars);

[GenerateSerializer]
[Immutable]
[Alias("Pricing.OptionRouteReading")]
public sealed record OptionRouteReading(
    [property: Id(0)] decimal Quantity,
    [property: Id(1)] decimal QuantityWithoutVenue,
    [property: Id(2)] double? AveragePrice,
    [property: Id(3)] double FeesInDollars,
    [property: Id(4)] double CostInDollars,
    [property: Id(5)] OptionRouteShareReading[] Shares);

[GenerateSerializer]
[Immutable]
[Alias("Pricing.OptionRouteShareReading")]
public sealed record OptionRouteShareReading(
    [property: Id(0)] string Venue,
    [property: Id(1)] decimal Quantity,
    [property: Id(2)] double Price,
    [property: Id(3)] double FeesInDollars,
    [property: Id(4)] string[] PremiumCurrencies);
