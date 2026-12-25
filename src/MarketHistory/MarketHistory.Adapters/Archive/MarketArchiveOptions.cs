namespace MarketHistory.Adapters.Archive;

public sealed class MarketArchiveOptions
{
    public const string SectionName = "MarketHistory:Archive";

    public string Directory { get; set; } = "";

    public Uri? BlobContainer { get; set; }

    public int DaysToCatchUp { get; set; } = 7;
}
