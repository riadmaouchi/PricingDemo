using System.Text.Json.Serialization;

namespace MarketNews.Adapters.VenueSources;

public sealed class OkxAnnouncements(HttpClient httpClient)
    : CategorisedAnnouncements(VenueName, "okx.com", ["announcements-trading-updates", "announcements-delistings"])
{
    public const string VenueName = "OKX";

    public static readonly Uri BaseAddress = new("https://www.okx.com/");

    protected override async Task<IEnumerable<AnnouncementPage>?> ReadPagesAsync(string category, CancellationToken cancellationToken)
    {
        var answer = await httpClient.GetFromJsonAsync<Answer>($"api/v5/support/announcements?annType={category}&page=1", cancellationToken);
        return answer?.Listings is [var listing, ..]
            ? listing.Announcements?.Select(published => new AnnouncementPage(published.Title, published.Link, published.PublishedAt))
            : null;
    }

    private sealed record Answer([property: JsonPropertyName("data")] IReadOnlyList<Listing>? Listings);

    private sealed record Listing([property: JsonPropertyName("details")] IReadOnlyList<Published>? Announcements);

    private sealed record Published(
        [property: JsonPropertyName("title")] string? Title,
        [property: JsonPropertyName("url")] string? Link,
        [property: JsonPropertyName("pTime"), JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)] long PublishedAt);
}
