namespace MarketNews.Entities;

public sealed record VenueNews(IReadOnlyList<VenueAnnouncement> Announcements, IReadOnlyList<string> UnavailableVenues)
{
    public static readonly TimeSpan LongestPeriod = TimeSpan.FromDays(31);

    public static readonly TimeSpan ReadingLifetime = TimeSpan.FromHours(1);

    public static VenueNews Of(
        IEnumerable<VenueAnnouncement> announcements,
        IReadOnlyCollection<string> underlyings,
        IEnumerable<string> venues,
        IReadOnlyList<SourceReading> readings,
        DateTimeOffset now) =>
        new(
            [.. announcements.Where(announcement => announcement.Concerns(underlyings)).OrderByDescending(announcement => announcement.PublishedAt)],
            [.. venues.Where(venue => !readings.Any(reading => reading.Source == venue && now - reading.ReadAt <= ReadingLifetime)).Order(StringComparer.Ordinal)]);
}
