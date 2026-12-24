using MarketNews.Entities;
using MarketNews.UseCases;

namespace MarketNews.Adapters.VenueSources;

public readonly record struct AnnouncementPage(string? Title, string? Address, long PublishedAtInMilliseconds);

public abstract class CategorisedAnnouncements(string venue, string site, IReadOnlyList<string> categories) : IVenueAnnouncementSource
{
    public string Venue => venue;

    public Task<IReadOnlyList<VenueAnnouncement>?> LatestAnnouncementsAsync(CancellationToken cancellationToken) =>
        NewsSourceResponses.ReadCategoriesAsync(
            categories,
            async category => AnnouncementsOf(await ReadPagesAsync(category, cancellationToken)),
            cancellationToken);

    protected abstract Task<IEnumerable<AnnouncementPage>?> ReadPagesAsync(string category, CancellationToken cancellationToken);

    private IReadOnlyList<VenueAnnouncement>? AnnouncementsOf(IEnumerable<AnnouncementPage>? pages) =>
        pages is null ? null : [.. pages.Select(AnnouncementOf).OfType<VenueAnnouncement>()];

    private VenueAnnouncement? AnnouncementOf(AnnouncementPage page) =>
        VenueLinks.On(site, page.Address) is { } link
            ? VenueAnnouncement.Of(venue, VenueLinks.PageOf(link), page.Title ?? string.Empty, link, DateTimeOffset.FromUnixTimeMilliseconds(page.PublishedAtInMilliseconds))
            : null;
}
