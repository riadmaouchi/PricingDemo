namespace MarketData.Entities;

public readonly record struct TradedSecond(
    string UnderlyingSymbol,
    string Venue,
    DateTimeOffset StartsAt,
    double Volume,
    double Low,
    double High,
    double VolumeWeightedPrice,
    int TradeCount);

public sealed class TradedVolumeBook
{
    public static readonly TimeSpan LateTradeGrace = TimeSpan.FromSeconds(2);

    private readonly object gate = new();
    private readonly Dictionary<(string UnderlyingSymbol, string Venue, DateTimeOffset StartsAt), Accumulation> open = [];
    private readonly Dictionary<(string UnderlyingSymbol, string Venue), DateTimeOffset> publishedUpTo = [];

    public bool Record(UnderlyingPriceQuote trade)
    {
        if (trade.TradedQuantity is not { } quantity || !double.IsFinite(quantity) || quantity <= 0 || !double.IsFinite(trade.Price) || trade.Price <= 0)
        {
            return false;
        }

        var startsAt = SecondOf(trade.QuotedAt);
        lock (gate)
        {
            if (publishedUpTo.TryGetValue((trade.UnderlyingSymbol, trade.Source), out var published) && startsAt <= published)
            {
                return false;
            }

            var key = (trade.UnderlyingSymbol, trade.Source, startsAt);
            open[key] = open.TryGetValue(key, out var current) ? current.With(trade.Price, quantity) : Accumulation.Of(trade.Price, quantity);
            return true;
        }
    }

    public IReadOnlyList<TradedSecond> TakeFinishedSeconds(DateTimeOffset now)
    {
        lock (gate)
        {
            var finished = open
                .Where(entry => entry.Key.StartsAt.AddSeconds(1) + LateTradeGrace <= now)
                .OrderBy(entry => entry.Key.StartsAt)
                .ThenBy(entry => entry.Key.UnderlyingSymbol, StringComparer.Ordinal)
                .ThenBy(entry => entry.Key.Venue, StringComparer.Ordinal)
                .ToList();
            foreach (var (key, _) in finished)
            {
                open.Remove(key);
                var venueKey = (key.UnderlyingSymbol, key.Venue);
                if (!publishedUpTo.TryGetValue(venueKey, out var published) || key.StartsAt > published)
                {
                    publishedUpTo[venueKey] = key.StartsAt;
                }
            }

            return [.. finished.Select(entry => entry.Value.ToSecond(entry.Key.UnderlyingSymbol, entry.Key.Venue, entry.Key.StartsAt))];
        }
    }

    private static DateTimeOffset SecondOf(DateTimeOffset instant) =>
        new(instant.UtcTicks - (instant.UtcTicks % TimeSpan.TicksPerSecond), TimeSpan.Zero);

    private readonly record struct Accumulation(double Volume, double Notional, double Low, double High, int TradeCount)
    {
        public static Accumulation Of(double price, double quantity) => new(quantity, price * quantity, price, price, 1);

        public Accumulation With(double price, double quantity) =>
            new(Volume + quantity, Notional + (price * quantity), Math.Min(Low, price), Math.Max(High, price), TradeCount + 1);

        public TradedSecond ToSecond(string underlyingSymbol, string venue, DateTimeOffset startsAt) =>
            new(underlyingSymbol, venue, startsAt, Volume, Low, High, Notional / Volume, TradeCount);
    }
}
