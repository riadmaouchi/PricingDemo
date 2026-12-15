namespace MarketData.Entities;

public enum QuotedOptionRight : byte
{
    Call,
    Put,
}

public sealed record ListedOptionQuote(
    string VenueSymbol,
    decimal Strike,
    QuotedOptionRight Right,
    decimal? BidPrice,
    decimal? AskPrice,
    decimal? MarkPrice,
    double? MarkImpliedVolatility,
    decimal? BidAmount = null,
    decimal? AskAmount = null,
    DateTimeOffset? QuotedAt = null)
{
    public bool HasSameMarketAs(ListedOptionQuote other) =>
        VenueSymbol == other.VenueSymbol
        && Strike == other.Strike
        && Right == other.Right
        && BidPrice == other.BidPrice
        && AskPrice == other.AskPrice
        && MarkPrice == other.MarkPrice
        && EqualityComparer<double?>.Default.Equals(MarkImpliedVolatility, other.MarkImpliedVolatility)
        && BidAmount == other.BidAmount
        && AskAmount == other.AskAmount;
}

public readonly record struct VenueForward(decimal Price, decimal IndexPrice, bool IsFuturesPrice)
{
    public bool IsUsable => Price > 0 && IndexPrice > 0;

    public static VenueForward? Of(decimal? price, decimal? indexPrice, bool isFuturesPrice) =>
        price is > 0 && indexPrice is > 0 ? new VenueForward(price.Value, indexPrice.Value, isFuturesPrice) : null;
}

public sealed record OptionChainQuotes(
    string UnderlyingSymbol,
    DateOnly ExpiryDate,
    string Venue,
    DateTimeOffset QuotedAt,
    IReadOnlyList<ListedOptionQuote> Quotes,
    VenueForward? Forward = null)
{
    public string ChainKey => $"{UnderlyingSymbol}|{ExpiryDate:yyyy-MM-dd}|{Venue}";
}
