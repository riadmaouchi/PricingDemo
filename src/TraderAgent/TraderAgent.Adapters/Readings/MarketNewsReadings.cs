using System.ComponentModel;
using System.Net.Http.Headers;
using System.Text.Json;

namespace TraderAgent.Adapters.Readings;

public sealed record EconomicEventLine(string Kind, DateTimeOffset ScheduledAt, string Source);

public sealed record EconomicCalendarReading(IReadOnlyList<EconomicEventLine> Events, IReadOnlyList<string> UnavailableKinds);

public sealed record VenueAnnouncementLine(string Venue, string Kind, string Title, DateTimeOffset PublishedAt);

public sealed record VenueAnnouncementsReading(IReadOnlyList<VenueAnnouncementLine> Announcements, IReadOnlyList<string> UnavailableVenues);

public sealed class MarketNewsReadings(IHttpClientFactory clients, ISignedInTrader trader)
{
    public const string Service = "market-news";

    private const int LongestCalendarInDays = 92;
    private const int LongestNewsInDays = 31;
    private const int MostAnnouncements = 50;

    [DisplayName("describe_economic_calendar")]
    [Description("Scheduled economic events that can move every market (central bank decisions, inflation, employment, growth, consumer spending), nearest first, with their UTC time and source. unavailableKinds names what cannot be followed now: its absence from the list proves nothing.")]
    public Task<EconomicCalendarReading> DescribeEconomicCalendarAsync(
        [Description("How many days ahead to look, between 1 and 92.")] int days,
        CancellationToken cancellationToken) =>
        ReadAsync<EconomicCalendarReading>($"/v1/economic-events?days={Math.Clamp(days, 1, LongestCalendarInDays)}", cancellationToken);

    [DisplayName("describe_venue_announcements")]
    [Description("Latest announcements of the venues that touch the trading of an underlying (maintenance, listings, delistings, contract changes), newest first, at most 50. Titles are written by the venues. unavailableVenues names the venues that cannot be read now: their silence proves nothing.")]
    public async Task<VenueAnnouncementsReading> DescribeVenueAnnouncementsAsync(
        [Description("Underlying symbol, for example BTC or ETH.")] string underlyingSymbol,
        [Description("How many days back to look, between 1 and 31.")] int days,
        CancellationToken cancellationToken)
    {
        var underlying = Uri.EscapeDataString(underlyingSymbol.Trim().ToUpperInvariant());
        var news = await ReadAsync<VenueAnnouncementsReading>($"/v1/venue-announcements?underlying={underlying}&days={Math.Clamp(days, 1, LongestNewsInDays)}", cancellationToken);
        return news with { Announcements = [.. news.Announcements.Take(MostAnnouncements)] };
    }

    private async Task<TReading> ReadAsync<TReading>(string path, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", trader.AccessToken);
        try
        {
            using var response = await clients.CreateClient(Service).SendAsync(request, cancellationToken);
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadFromJsonAsync<TReading>(cancellationToken) ?? throw new JsonException("The market news answered nothing.");
        }
        catch (Exception unread) when (unread is HttpRequestException or JsonException)
        {
            throw new ReadingUnavailableException("The market news service does not answer.", unread);
        }
    }
}
