namespace MarketNews.Adapters.Persistence;

public sealed class EconomicEventRecord
{
    public string Source { get; set; } = string.Empty;

    public string Kind { get; set; } = string.Empty;

    public DateTimeOffset ScheduledAt { get; set; }
}

public sealed class VenueAnnouncementRecord
{
    public string Venue { get; set; } = string.Empty;

    public string SourceId { get; set; } = string.Empty;

    public string Kind { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    public string? Link { get; set; }

    public DateTimeOffset PublishedAt { get; set; }
}

public sealed class SourceReadingRecord
{
    public string Source { get; set; } = string.Empty;

    public DateTimeOffset ReadAt { get; set; }
}
