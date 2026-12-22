namespace MarketHistory.Entities;

public sealed record RecordedSpotTick(string UnderlyingSymbol, string Venue, decimal Price, DateTimeOffset QuotedAt)
{
    public static RecordedSpotTick? Of(string underlyingSymbol, string venue, double price, DateTimeOffset quotedAt) =>
        string.IsNullOrWhiteSpace(underlyingSymbol) || string.IsNullOrWhiteSpace(venue) || !double.IsFinite(price) || price <= 0
            ? null
            : new RecordedSpotTick(underlyingSymbol.Trim().ToUpperInvariant(), venue.Trim().ToLowerInvariant(), (decimal)price, quotedAt.ToUniversalTime());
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
    DateTimeOffset SampledAt)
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
