using MarketNews.Entities;
using MarketNews.UseCases;
using Microsoft.EntityFrameworkCore;

namespace MarketNews.Adapters.Persistence;

public sealed class EntityFrameworkVenueAnnouncementStore(MarketNewsDbContext context) : IVenueAnnouncementStore
{
    public static readonly TimeSpan Retention = TimeSpan.FromDays(92);

    public Task KeepAsync(SourceReading reading, IReadOnlyList<VenueAnnouncement> announcements, CancellationToken cancellationToken) =>
        context.KeepWithTheNewestReadingAsync(
            reading,
            async token =>
            {
                var forgottenBefore = reading.ReadAt - Retention;
                await context.VenueAnnouncements.Where(announcement => announcement.PublishedAt < forgottenBefore).ExecuteDeleteAsync(token);
                var known = await context.VenueAnnouncements.Where(announcement => announcement.Venue == reading.Source).ToDictionaryAsync(announcement => announcement.SourceId, token);
                foreach (var announcement in announcements.Where(announcement => announcement.PublishedAt >= forgottenBefore))
                {
                    if (!known.TryGetValue(announcement.SourceId, out var record))
                    {
                        record = new VenueAnnouncementRecord { Venue = reading.Source, SourceId = announcement.SourceId };
                        context.VenueAnnouncements.Add(record);
                    }

                    record.Kind = announcement.Kind.ToString();
                    record.Title = announcement.Title;
                    record.Link = announcement.Link?.AbsoluteUri;
                    record.PublishedAt = announcement.PublishedAt.ToUniversalTime();
                }
            },
            cancellationToken);

    public async Task<IReadOnlyList<VenueAnnouncement>> AnnouncementsSinceAsync(DateTimeOffset since, CancellationToken cancellationToken) =>
    [
        .. (await context.VenueAnnouncements.AsNoTracking().Where(announcement => announcement.PublishedAt >= since).ToListAsync(cancellationToken))
            .Select(announcement => new VenueAnnouncement(
                announcement.Venue,
                announcement.SourceId,
                Enum.Parse<VenueAnnouncementKind>(announcement.Kind),
                announcement.Title,
                announcement.Link is { } link ? new Uri(link) : null,
                announcement.PublishedAt)),
    ];

    public Task<IReadOnlyList<SourceReading>> ReadingsAsync(CancellationToken cancellationToken) => context.AllReadingsAsync(cancellationToken);
}
