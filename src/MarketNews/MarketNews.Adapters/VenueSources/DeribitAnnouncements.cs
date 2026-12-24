using System.Globalization;
using System.Text.Json.Serialization;
using MarketNews.Entities;
using MarketNews.UseCases;

namespace MarketNews.Adapters.VenueSources;

public sealed class DeribitAnnouncements(HttpClient httpClient) : IVenueAnnouncementSource
{
    public const string VenueName = "Deribit";

    public static readonly Uri BaseAddress = new("https://www.deribit.com/");

    public string Venue => VenueName;

    public Task<IReadOnlyList<VenueAnnouncement>?> LatestAnnouncementsAsync(CancellationToken cancellationToken) =>
        NewsSourceResponses.ReadOrNothingAsync(
            async () => AnnouncementsOf(await httpClient.GetFromJsonAsync<Answer>("api/v2/public/get_announcements?count=50", cancellationToken)),
            cancellationToken);

    private static IReadOnlyList<VenueAnnouncement>? AnnouncementsOf(Answer? answer) =>
        answer?.Result is { Count: > 0 } published
            ?
            [
                .. published
                    .Select(announcement => VenueAnnouncement.Of(
                        VenueName,
                        announcement.Id.ToString(CultureInfo.InvariantCulture),
                        announcement.Title ?? string.Empty,
                        null,
                        DateTimeOffset.FromUnixTimeMilliseconds(announcement.PublishedAt)))
                    .OfType<VenueAnnouncement>(),
            ]
            : null;

    private sealed record Answer([property: JsonPropertyName("result")] IReadOnlyList<Published>? Result);

    private sealed record Published(
        [property: JsonPropertyName("id")] long Id,
        [property: JsonPropertyName("title")] string? Title,
        [property: JsonPropertyName("publication_timestamp")] long PublishedAt);
}
