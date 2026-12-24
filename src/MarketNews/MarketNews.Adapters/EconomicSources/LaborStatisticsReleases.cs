using System.Text.Json.Serialization;
using MarketNews.Entities;
using MarketNews.UseCases;

namespace MarketNews.Adapters.EconomicSources;

public sealed class LaborStatisticsReleases(HttpClient httpClient, string? fredApiKey) : IEconomicEventSource
{
    public const string SourceName = "bureau-of-labor-statistics";

    public static readonly Uri BaseAddress = new("https://api.stlouisfed.org/");

    private const int LatestDatesRead = 24;
    private static readonly TimeOnly ReleaseTime = new(8, 30);

    private static readonly IReadOnlyDictionary<int, EconomicEventKind> KindByFredRelease = new Dictionary<int, EconomicEventKind>
    {
        [10] = EconomicEventKind.Inflation,
        [50] = EconomicEventKind.Employment,
    };

    public string Name => SourceName;

    public IReadOnlyList<EconomicEventKind> Kinds { get; } = [.. KindByFredRelease.Values];

    public async Task<IReadOnlyList<EconomicEvent>?> AnnouncedEventsAsync(CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(fredApiKey))
        {
            return null;
        }

        var events = new List<EconomicEvent>();
        foreach (var (release, kind) in KindByFredRelease)
        {
            if (await EconomicSourceResponses.ReadOrNothingAsync(() => EventsOfAsync(release, kind, cancellationToken), cancellationToken) is not { Count: > 0 } dates)
            {
                return null;
            }

            events.AddRange(dates);
        }

        return events;
    }

    private async Task<IReadOnlyList<EconomicEvent>> EventsOfAsync(int release, EconomicEventKind kind, CancellationToken cancellationToken)
    {
        var address = $"fred/release/dates?release_id={release}&include_release_dates_with_no_data=true&sort_order=desc&limit={LatestDatesRead}&file_type=json&api_key={Uri.EscapeDataString(fredApiKey!)}";
        var response = await httpClient.GetFromJsonAsync<FredReleaseDates>(address, cancellationToken);
        return [.. (response?.ReleaseDates ?? []).Select(published => new EconomicEvent(kind, WashingtonTime.At(published.Date, ReleaseTime), SourceName))];
    }

    private sealed record FredReleaseDates([property: JsonPropertyName("release_dates")] IReadOnlyList<FredReleaseDate>? ReleaseDates);

    private sealed record FredReleaseDate([property: JsonPropertyName("date")] DateOnly Date);
}
