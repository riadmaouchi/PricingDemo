using MarketNews.Entities;

namespace MarketNews.UseCases;

public sealed record VenueAnnouncementsRefresh(string Venue, bool IsRead);

public sealed class RefreshVenueAnnouncements(IEnumerable<IVenueAnnouncementSource> sources, IVenueAnnouncementStore store, TimeProvider timeProvider)
{
    public async Task<IReadOnlyList<VenueAnnouncementsRefresh>> RefreshAsync(CancellationToken cancellationToken)
    {
        var refreshes = new List<VenueAnnouncementsRefresh>();
        foreach (var source in sources)
        {
            var announcements = await source.LatestAnnouncementsAsync(cancellationToken);
            if (announcements is not null)
            {
                await store.KeepAsync(
                    new SourceReading(source.Venue, timeProvider.GetUtcNow()),
                    [.. announcements.DistinctBy(announcement => announcement.SourceId)],
                    cancellationToken);
            }

            refreshes.Add(new VenueAnnouncementsRefresh(source.Venue, announcements is not null));
        }

        return refreshes;
    }
}
