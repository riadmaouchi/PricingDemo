namespace MarketHistory.Entities;

public sealed record RecordedSpotTick(string UnderlyingSymbol, string Venue, decimal Price, DateTimeOffset QuotedAt)
{
    public static RecordedSpotTick? Of(string underlyingSymbol, string venue, double price, DateTimeOffset quotedAt) =>
        string.IsNullOrWhiteSpace(underlyingSymbol) || string.IsNullOrWhiteSpace(venue) || !double.IsFinite(price) || price <= 0
            ? null
            : new RecordedSpotTick(underlyingSymbol.Trim().ToUpperInvariant(), venue.Trim().ToLowerInvariant(), (decimal)price, quotedAt.ToUniversalTime());
}

public sealed record RecordedForward(decimal Price, decimal IndexPrice, bool IsFuturesPrice)
{
    public static RecordedForward? Of(decimal? price, decimal? indexPrice, bool isFuturesPrice) =>
        price is > 0 && indexPrice is > 0 ? new RecordedForward(price.Value, indexPrice.Value, isFuturesPrice) : null;
}

public sealed record RecordedOptionQuote(
    string UnderlyingSymbol,
    DateOnly ExpiryDate,
    string Venue,
    string VenueSymbol,
    decimal Strike,
    string Right,
    decimal? BidPrice,
    decimal? AskPrice,
    decimal? MarkPrice,
    double? MarkImpliedVolatility,
    DateTimeOffset SampledAt,
    decimal? BidAmount = null,
    decimal? AskAmount = null,
    RecordedForward? Forward = null)
{
    public static DateTimeOffset SecondOf(DateTimeOffset quotedAt)
    {
        var utc = quotedAt.ToUniversalTime();
        return new DateTimeOffset(utc.Ticks - (utc.Ticks % TimeSpan.TicksPerSecond), TimeSpan.Zero);
    }
}

public readonly record struct PeriodBenchmark(decimal? TimeWeightedPrice, int Ticks)
{
    public static PeriodBenchmark Of(IReadOnlyList<RecordedSpotTick> ticks) =>
        new(ticks.Count == 0 ? null : ticks.Average(tick => tick.Price), ticks.Count);
}

public sealed record RecordedTradedSecond(
    string UnderlyingSymbol,
    string Venue,
    DateTimeOffset StartsAt,
    decimal Volume,
    decimal Low,
    decimal High,
    decimal VolumeWeightedPrice,
    int TradeCount)
{
    public static RecordedTradedSecond? Of(
        string underlyingSymbol,
        string venue,
        DateTimeOffset startsAt,
        double volume,
        double low,
        double high,
        double volumeWeightedPrice,
        int tradeCount) =>
        string.IsNullOrWhiteSpace(underlyingSymbol)
        || string.IsNullOrWhiteSpace(venue)
        || !double.IsFinite(volume) || volume <= 0
        || !double.IsFinite(low) || low <= 0
        || !double.IsFinite(high) || high < low
        || !double.IsFinite(volumeWeightedPrice) || volumeWeightedPrice < low || volumeWeightedPrice > high
        || tradeCount <= 0
            ? null
            : new RecordedTradedSecond(
                underlyingSymbol.Trim().ToUpperInvariant(),
                venue.Trim().ToLowerInvariant(),
                RecordedOptionQuote.SecondOf(startsAt),
                (decimal)volume,
                (decimal)low,
                (decimal)high,
                (decimal)volumeWeightedPrice,
                tradeCount);
}
