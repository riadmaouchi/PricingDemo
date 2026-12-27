namespace Pricing.Contracts;

[GenerateSerializer]
[Immutable]
[Alias("Pricing.ChainOpportunitiesReading")]
public sealed record ChainOpportunitiesReading(
    [property: Id(0)] EdgeReading[] Edges,
    [property: Id(1)] CrossedMarketReading[] CrossedMarkets);

[GenerateSerializer]
[Immutable]
[Alias("Pricing.EdgeReading")]
public sealed record EdgeReading(
    [property: Id(0)] Guid OptionId,
    [property: Id(1)] double Strike,
    [property: Id(2)] OptionRightCode Right,
    [property: Id(3)] bool IsToBuy,
    [property: Id(4)] double Price,
    [property: Id(5)] double Amount,
    [property: Id(6)] double FairValue,
    [property: Id(7)] double EdgeInDollars,
    [property: Id(8)] double EdgeInTicks);

[GenerateSerializer]
[Immutable]
[Alias("Pricing.CrossedMarketReading")]
public sealed record CrossedMarketReading(
    [property: Id(0)] Guid OptionId,
    [property: Id(1)] double Strike,
    [property: Id(2)] OptionRightCode Right,
    [property: Id(3)] string BuyVenue,
    [property: Id(4)] double BuyPrice,
    [property: Id(5)] string SellVenue,
    [property: Id(6)] double SellPrice,
    [property: Id(7)] double Amount,
    [property: Id(8)] double FeesInDollars,
    [property: Id(9)] double NetInDollars);
