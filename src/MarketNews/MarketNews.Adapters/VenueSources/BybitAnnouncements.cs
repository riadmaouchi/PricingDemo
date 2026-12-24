using System.Text.Json.Serialization;

namespace MarketNews.Adapters.VenueSources;

public sealed class BybitAnnouncements(HttpClient httpClient)
    : CategorisedAnnouncements(VenueName, "bybit.com", ["maintenance_updates", "delistings"])
{
    public const string VenueName = "Bybit";

    public static readonly Uri BaseAddress = new("https://api.bybit.com/");

    protected override async Task<IEnumerable<AnnouncementPage>?> ReadPagesAsync(string category, CancellationToken cancellationToken) =>
        (await httpClient.GetFromJsonAsync<Answer>($"v5/announcements/index?locale=en-US&type={category}&limit=50", cancellationToken))
            ?.Result?.Announcements?.Select(published => new AnnouncementPage(published.Title, published.Link, published.PublishedAt));

    private sealed record Answer([property: JsonPropertyName("result")] Listing? Result);

    private sealed record Listing([property: JsonPropertyName("list")] IReadOnlyList<Published>? Announcements);

    private sealed record Published(
        [property: JsonPropertyName("title")] string? Title,
        [property: JsonPropertyName("url")] string? Link,
        [property: JsonPropertyName("publishTime")] long PublishedAt);
}
