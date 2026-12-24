using MarketNews.Entities;

namespace MarketNews.Adapters.VenueSources;

public readonly record struct AnnouncementPage(string? Title, string? Address, long PublishedAtInMilliseconds);

public sealed record AnnouncementPages(string Venue, string Site)
{
    public IReadOnlyList<VenueAnnouncement>? AnnouncementsOf(IEnumerable<AnnouncementPage>? pages) =>
        pages is null ? null : [.. pages.Select(AnnouncementOf).OfType<VenueAnnouncement>()];

    private VenueAnnouncement? AnnouncementOf(AnnouncementPage page) =>
        VenueLinks.On(Site, page.Address) is { } link
            ? VenueAnnouncement.Of(Venue, VenueLinks.PageOf(link), page.Title ?? string.Empty, link, DateTimeOffset.FromUnixTimeMilliseconds(page.PublishedAtInMilliseconds))
            : null;
}
