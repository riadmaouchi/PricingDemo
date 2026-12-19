namespace Pricing.Entities;

public readonly record struct StablecoinBasis(double DollarsPerToken, DateTimeOffset QuotedAt)
{
    public const string Token = "USDT";

    public const double MaximumDepeg = 0.005;

    public static readonly TimeSpan Staleness = TimeSpan.FromMinutes(5);

    public bool IsFreshAt(DateTimeOffset now) => now - QuotedAt <= Staleness && double.IsFinite(DollarsPerToken) && DollarsPerToken > 0;

    public bool IsDepegged => Math.Abs(DollarsPerToken - 1) > MaximumDepeg;
}

public static class VenueQuoteCurrency
{
    private static readonly HashSet<string> QuotedInStablecoin = new(["binance", "bybit"], StringComparer.OrdinalIgnoreCase);

    public static bool IsQuotedInStablecoin(string venue) => QuotedInStablecoin.Contains(venue);
}
