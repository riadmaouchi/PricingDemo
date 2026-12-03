using MessagePack;

namespace MarketData.Contracts;

[MessagePackObject(keyAsPropertyName: true)]
public sealed record ListedOptionQuoteLine(
    string VenueSymbol,
    decimal Strike,
    string Right,
    decimal? BidPrice,
    decimal? AskPrice,
    decimal? MarkPrice,
    double? MarkImpliedVolatility,
    decimal? BidAmount = null,
    decimal? AskAmount = null,
    DateTimeOffset? QuotedAt = null);

[MessagePackObject(keyAsPropertyName: true)]
public sealed record OptionChainQuotesTick(
    string UnderlyingSymbol,
    DateOnly ExpiryDate,
    string Venue,
    DateTimeOffset QuotedAt,
    IReadOnlyList<ListedOptionQuoteLine> Quotes,
    decimal? ForwardPrice = null,
    decimal? ForwardIndexPrice = null,
    bool IsForwardFuturesPrice = false);
