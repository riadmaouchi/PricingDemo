namespace Pricing.Entities;

public readonly record struct VenueSpotQuote(string Venue, double Price, DateTimeOffset QuotedAt);

public sealed class CompositeSpot(TimeSpan venueQuoteStalenessThreshold)
{
    private readonly Dictionary<string, VenueSpotQuote> latestByVenue = new(StringComparer.Ordinal);

    public int VenueCount => latestByVenue.Count;

    public IReadOnlyCollection<VenueSpotQuote> LatestByVenue => latestByVenue.Values;

    public int LastContributorCount { get; private set; }

    public bool Record(VenueSpotQuote quote)
    {
        if (!double.IsFinite(quote.Price) || quote.Price <= 0)
        {
            return false;
        }

        if (latestByVenue.TryGetValue(quote.Venue, out var latest) && latest.QuotedAt >= quote.QuotedAt)
        {
            return false;
        }

        latestByVenue[quote.Venue] = quote;
        return true;
    }

    public SpotQuote? IndexAt(DateTimeOffset now)
    {
        Span<double> freshPrices = stackalloc double[Math.Max(latestByVenue.Count, 1)];
        var freshCount = 0;
        var latestQuotedAt = DateTimeOffset.MinValue;
        foreach (var quote in latestByVenue.Values)
        {
            if (now - quote.QuotedAt > venueQuoteStalenessThreshold)
            {
                continue;
            }

            freshPrices[freshCount++] = quote.Price;
            latestQuotedAt = quote.QuotedAt > latestQuotedAt ? quote.QuotedAt : latestQuotedAt;
        }

        LastContributorCount = freshCount;
        return freshCount == 0 ? null : new SpotQuote(Median(freshPrices[..freshCount]), latestQuotedAt);
    }

    public static double Median(Span<double> prices)
    {
        prices.Sort();
        var middle = prices.Length / 2;
        return prices.Length % 2 == 1 ? prices[middle] : (prices[middle - 1] + prices[middle]) / 2.0;
    }
}
