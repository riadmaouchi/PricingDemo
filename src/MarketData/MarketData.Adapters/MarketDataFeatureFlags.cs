namespace MarketData.Adapters;

public static class MarketDataFeatureFlags
{
    public static string VenueEnabled(string venueName) => $"market-data-venue-{venueName}-enabled";
}
