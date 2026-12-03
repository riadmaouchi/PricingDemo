namespace MarketData.Adapters.FeedSharing;

public sealed class MarketDataEdgeOptions
{
    public const string ConfigurationSectionName = "MarketData:Edge";

    public bool Enabled { get; set; }

    public int Partitions { get; set; } = 64;

    public int MaximumPairs { get; set; } = 32;

    public TimeSpan CoverDelay { get; set; } = TimeSpan.FromMilliseconds(50);

    public TimeSpan PairLiveness { get; set; } = TimeSpan.FromSeconds(3);
}
