namespace MarketData.Entities;

public sealed class VenueSpotBook
{
    private readonly object gate = new();
    private readonly Dictionary<(string UnderlyingSymbol, string Venue), VenueSpot> latest = [];

    public void Record(UnderlyingPriceQuote venueQuote)
    {
        if (!double.IsFinite(venueQuote.Price) || venueQuote.Price <= 0)
        {
            return;
        }

        lock (gate)
        {
            var key = (venueQuote.UnderlyingSymbol, venueQuote.Source);
            var published = venueQuote;
            if (latest.TryGetValue(key, out var current))
            {
                if (VenueTimeOrder.PublishedTimeOf(venueQuote.QuotedAt, venueQuote.Price.CompareTo(current.Quote.Price) == 0, current.VenueTime, current.Quote.QuotedAt) is not { } publishedTime)
                {
                    return;
                }

                published = venueQuote with { QuotedAt = publishedTime };
            }

            latest[key] = new VenueSpot(published, HasChanged: true, venueQuote.QuotedAt);
        }
    }

    public IReadOnlyList<UnderlyingPriceQuote> TakeChangedQuotes()
    {
        lock (gate)
        {
            var changed = new List<UnderlyingPriceQuote>();
            foreach (var spot in latest.Values)
            {
                if (spot.HasChanged)
                {
                    changed.Add(spot.Quote);
                }
            }

            foreach (var quote in changed)
            {
                var key = (quote.UnderlyingSymbol, quote.Source);
                latest[key] = latest[key] with { HasChanged = false };
            }

            return changed;
        }
    }

    private readonly record struct VenueSpot(UnderlyingPriceQuote Quote, bool HasChanged, DateTimeOffset VenueTime);
}
