using System.Text.Json.Serialization;
using MarketNews.Entities;
using MarketNews.UseCases;

namespace MarketNews.Adapters.VenueSources;

public sealed class OkxAnnouncements(HttpClient httpClient) : IVenueAnnouncementSource
{
    public const string VenueName = "OKX";

    public static readonly Uri BaseAddress = new("https://www.okx.com/");

    private static readonly string[] Categories = ["announcements-trading-updates", "announcements-delistings"];

    public string Venue => VenueName;

    public Task<IReadOnlyList<VenueAnnouncement>?> LatestAnnouncementsAsync(CancellationToken cancellationToken) =>
        NewsSourceResponses.ReadCategoriesAsync(
            Categories,
            async category => AnnouncementsOf(await httpClient.GetFromJsonAsync<Answer>($"api/v5/support/announcements?annType={category}&page=1", cancellationToken)),
            cancellationToken);

    private static IReadOnlyList<VenueAnnouncement>? AnnouncementsOf(Answer? answer) =>
        answer?.Pages is [{ Announcements: { } published }, ..]
            ?
            [
                .. published
                    .Select(announcement => VenueLinks.On("okx.com", announcement.Link) is { } link
                        ? VenueAnnouncement.Of(VenueName, VenueLinks.PageOf(link), announcement.Title ?? string.Empty, link, DateTimeOffset.FromUnixTimeMilliseconds(announcement.PublishedAt))
                        : null)
                    .OfType<VenueAnnouncement>(),
            ]
            : null;

    private sealed record Answer([property: JsonPropertyName("data")] IReadOnlyList<Page>? Pages);

    private sealed record Page([property: JsonPropertyName("details")] IReadOnlyList<Published>? Announcements);

    private sealed record Published(
        [property: JsonPropertyName("title")] string? Title,
        [property: JsonPropertyName("url")] string? Link,
        [property: JsonPropertyName("pTime"), JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)] long PublishedAt);
}
