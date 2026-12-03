namespace Pricing.Contracts;

[GenerateSerializer]
[Immutable]
[Alias("Pricing.OptionMarketQuoteLine")]
public readonly record struct OptionMarketQuoteLine(
    [property: Id(0)] double Strike,
    [property: Id(1)] OptionRightCode Right,
    [property: Id(2)] double BidPrice,
    [property: Id(3)] double AskPrice,
    [property: Id(4)] double MarkImpliedVolatility,
    [property: Id(5)] double BidAmount,
    [property: Id(6)] double AskAmount,
    [property: Id(7)] DateTimeOffset QuotedAt,
    [property: Id(8)] string VenueSymbol);

[GenerateSerializer]
[Immutable]
[Alias("Pricing.OptionChainMarketQuotes")]
public sealed record OptionChainMarketQuotes(
    [property: Id(0)] string Venue,
    [property: Id(1)] DateTimeOffset QuotedAt,
    [property: Id(2)] OptionMarketQuoteLine[] Quotes,
    [property: Id(3)] VenueForwardLine? Forward = null);

[GenerateSerializer]
[Immutable]
[Alias("Pricing.VenueForwardLine")]
public readonly record struct VenueForwardLine(
    [property: Id(0)] double Price,
    [property: Id(1)] double IndexPrice,
    [property: Id(2)] bool IsFuturesPrice,
    [property: Id(3)] DateTimeOffset QuotedAt);
