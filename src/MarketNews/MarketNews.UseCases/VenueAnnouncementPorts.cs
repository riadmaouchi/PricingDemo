using MarketNews.Entities;

namespace MarketNews.UseCases;

public interface IVenueAnnouncementSource
{
    string Venue { get; }

    Task<IReadOnlyList<VenueAnnouncement>?> LatestAnnouncementsAsync(CancellationToken cancellationToken);
}

public interface IVenueAnnouncementStore
{
    Task KeepAsync(SourceReading reading, IReadOnlyList<VenueAnnouncement> announcements, CancellationToken cancellationToken);

    Task<IReadOnlyList<VenueAnnouncement>> AnnouncementsSinceAsync(DateTimeOffset since, CancellationToken cancellationToken);

    Task<IReadOnlyList<SourceReading>> ReadingsAsync(CancellationToken cancellationToken);
}
