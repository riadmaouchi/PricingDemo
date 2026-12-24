namespace MarketNews.Adapters;

public sealed class MarketNewsOptions
{
    public const string SectionName = "MarketNews";

    public string? FredApiKey { get; set; }

    public TimeSpan CalendarRefreshInterval { get; set; } = TimeSpan.FromHours(6);

    public TimeSpan AnnouncementsRefreshInterval { get; set; } = TimeSpan.FromMinutes(5);
}
