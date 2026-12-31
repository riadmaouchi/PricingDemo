using HttpApiConventions;
using MarketNews.Entities;

namespace MarketNews.Api;

public sealed record EconomicEventResponse([property: WordsOf<EconomicEventKind>] string Kind, DateTimeOffset ScheduledAt, string Source);

public sealed record EconomicCalendarResponse(IReadOnlyList<EconomicEventResponse> Events, [property: WordsOf<EconomicEventKind>] IReadOnlyList<string> UnavailableKinds)
{
    public static EconomicCalendarResponse Of(EconomicCalendar calendar) =>
        new(
            [.. calendar.Events.Select(planned => new EconomicEventResponse(planned.Kind.ToString(), planned.ScheduledAt, planned.Source))],
            [.. calendar.UnavailableKinds.Select(kind => kind.ToString())]);
}

public sealed record VenueAnnouncementResponse(string Venue, [property: WordsOf<VenueAnnouncementKind>] string Kind, string Title, Uri? Link, DateTimeOffset PublishedAt);

public sealed record VenueNewsResponse(IReadOnlyList<VenueAnnouncementResponse> Announcements, IReadOnlyList<string> UnavailableVenues)
{
    public static VenueNewsResponse Of(VenueNews news) =>
        new(
            [.. news.Announcements.Select(announcement => new VenueAnnouncementResponse(announcement.Venue, announcement.Kind.ToString(), announcement.Title, announcement.Link, announcement.PublishedAt))],
            news.UnavailableVenues);
}
