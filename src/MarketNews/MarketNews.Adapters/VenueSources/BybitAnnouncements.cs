using System.Text.Json.Serialization;
using MarketNews.Entities;
using MarketNews.UseCases;

namespace MarketNews.Adapters.VenueSources;

public sealed class BybitAnnouncements(HttpClient httpClient) : IVenueAnnouncementSource
{
    public const string VenueName = "Bybit";

    public static readonly Uri BaseAddress = new("https://api.bybit.com/");

    private static readonly string[] Categories = ["maintenance_updates", "delistings"];

    public string Venue => VenueName;

    public Task<IReadOnlyList<VenueAnnouncement>?> LatestAnnouncementsAsync(CancellationToken cancellationToken) =>
        NewsSourceResponses.ReadCategoriesAsync(
            Categories,
            async category => AnnouncementsOf(await httpClient.GetFromJsonAsync<Answer>($"v5/announcements/index?locale=en-US&type={category}&limit=50", cancellationToken)),
            cancellationToken);

    private static IReadOnlyList<VenueAnnouncement>? AnnouncementsOf(Answer? answer) =>
        answer?.Result?.Announcements is { } published
            ?
            [
                .. published
                    .Select(announcement => VenueLinks.On("bybit.com", announcement.Link) is { } link
                        ? VenueAnnouncement.Of(VenueName, VenueLinks.PageOf(link), announcement.Title ?? string.Empty, link, DateTimeOffset.FromUnixTimeMilliseconds(announcement.PublishedAt))
                        : null)
                    .OfType<VenueAnnouncement>(),
            ]
            : null;

    private sealed record Answer([property: JsonPropertyName("result")] Listing? Result);

    private sealed record Listing([property: JsonPropertyName("list")] IReadOnlyList<Published>? Announcements);

    private sealed record Published(
        [property: JsonPropertyName("title")] string? Title,
        [property: JsonPropertyName("url")] string? Link,
        [property: JsonPropertyName("publishTime")] long PublishedAt);
}
