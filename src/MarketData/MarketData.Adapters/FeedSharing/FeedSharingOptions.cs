namespace MarketData.Adapters.FeedSharing;

public sealed class FeedSharingOptions
{
    public const string ConfigurationSectionName = "MarketData:Sharing";

    public bool Enabled { get; set; }

    public int ReplicaOrdinal { get; set; }

    public int LargestUnsplitUnderlying { get; set; } = 5_000;

    public TimeSpan CatalogRefreshInterval { get; set; } = TimeSpan.FromMinutes(5);

    public TimeSpan CatalogDeadline { get; set; } = TimeSpan.FromSeconds(10);
}
