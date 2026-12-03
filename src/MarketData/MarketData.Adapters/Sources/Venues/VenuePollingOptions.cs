namespace MarketData.Adapters.Sources.Venues;

public sealed class VenuePollingOptions
{
    public TimeSpan PollingInterval { get; set; } = TimeSpan.FromSeconds(1);
}
