using MarketNews.Entities;

namespace MarketNews.UseCases;

public sealed class ReadVenueNews(IEnumerable<IVenueAnnouncementSource> sources, IVenueAnnouncementStore store, TimeProvider timeProvider)
{
    public async Task<VenueNews> LatestAsync(TimeSpan period, IReadOnlyCollection<string> underlyings, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(period, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(period, VenueNews.LongestPeriod);
        var now = timeProvider.GetUtcNow();
        return VenueNews.Of(
            await store.AnnouncementsSinceAsync(now - period, cancellationToken),
            underlyings,
            sources.Select(source => source.Venue),
            await store.ReadingsAsync(cancellationToken),
            now);
    }
}
