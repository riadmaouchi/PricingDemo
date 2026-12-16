namespace Pricing.Entities;

public readonly record struct VenueSpotQuote(string Venue, double Price, DateTimeOffset QuotedAt);

public sealed class CompositeSpot(TimeSpan venueQuoteStalenessThreshold)
{
    private readonly Dictionary<string, VenueSpotQuote> latestByVenue = [with(StringComparer.Ordinal)];

    public int VenueCount => latestByVenue.Count;

    public IReadOnlyCollection<VenueSpotQuote> LatestByVenue => latestByVenue.Values;

    public const int MinimumContributors = 2;
    public const double MaximumDeviationFromTheMedian = 0.02;
    public static readonly TimeSpan FutureStampTolerance = TimeSpan.FromSeconds(1);

    public int LastContributorCount { get; private set; }

    public bool Record(VenueSpotQuote quote) => Record(quote, quote.QuotedAt);

    public bool Record(VenueSpotQuote quote, DateTimeOffset receivedAt)
    {
        if (!double.IsFinite(quote.Price) || quote.Price <= 0 || quote.QuotedAt - receivedAt > FutureStampTolerance)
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

        var agreeing = WithoutOutliers(freshPrices[..freshCount]);
        LastContributorCount = agreeing.Length;
        return agreeing.Length == 0 || agreeing.Length < Math.Min(MinimumContributors, latestByVenue.Count)
            ? null
            : new SpotQuote(Median(agreeing), latestQuotedAt);
    }

    private static Span<double> WithoutOutliers(Span<double> prices)
    {
        if (prices.Length < 2)
        {
            return prices;
        }

        var median = Median(prices);
        if (prices.Length == 2)
        {
            return Math.Abs((prices[1] / prices[0]) - 1) > MaximumDeviationFromTheMedian ? [] : prices;
        }

        var kept = 0;
        foreach (var price in prices)
        {
            if (Math.Abs((price / median) - 1) <= MaximumDeviationFromTheMedian)
            {
                prices[kept++] = price;
            }
        }

        return prices[..kept];
    }

    public static double Median(Span<double> prices)
    {
        prices.Sort();
        var middle = prices.Length / 2;
        return prices.Length % 2 == 1 ? prices[middle] : (prices[middle - 1] + prices[middle]) / 2.0;
    }
}
