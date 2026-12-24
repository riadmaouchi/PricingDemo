using System.Text.Json;
using MarketNews.Entities;
using MarketNews.UseCases;

namespace MarketNews.Adapters.EconomicSources;

public sealed class EconomicAnalysisReleases(HttpClient httpClient) : IEconomicEventSource
{
    public const string SourceName = "bureau-of-economic-analysis";

    public static readonly Uri BaseAddress = new("https://apps.bea.gov/");

    private static readonly IReadOnlyDictionary<string, EconomicEventKind> KindByRelease = new Dictionary<string, EconomicEventKind>
    {
        ["Gross Domestic Product"] = EconomicEventKind.GrossDomesticProduct,
        ["Personal Income and Outlays"] = EconomicEventKind.ConsumerSpending,
    };

    public string Name => SourceName;

    public IReadOnlyList<EconomicEventKind> Kinds { get; } = [.. KindByRelease.Values];

    public Task<IReadOnlyList<EconomicEvent>?> AnnouncedEventsAsync(CancellationToken cancellationToken) =>
        EconomicSourceResponses.ReadOrNothingAsync(
            async () => EventsIn(await httpClient.GetStringAsync("API/signup/release_dates.json", cancellationToken)),
            cancellationToken);

    public static IReadOnlyList<EconomicEvent> EventsIn(string json)
    {
        using var document = JsonDocument.Parse(json);
        var schedule = document.RootElement;
        return
        [
            .. KindByRelease
                .SelectMany(release => DatesOf(schedule, release.Key).Select(at => new EconomicEvent(release.Value, at, SourceName)))
                .Distinct(),
        ];
    }

    private static IEnumerable<DateTimeOffset> DatesOf(JsonElement schedule, string release)
    {
        if (schedule.ValueKind != JsonValueKind.Object
            || !schedule.TryGetProperty(release, out var published)
            || published.ValueKind != JsonValueKind.Object
            || !published.TryGetProperty("release_dates", out var dates)
            || dates.ValueKind != JsonValueKind.Array)
        {
            yield break;
        }

        foreach (var date in dates.EnumerateArray())
        {
            if (date.ValueKind == JsonValueKind.String && date.TryGetDateTimeOffset(out var at))
            {
                yield return at;
            }
        }
    }
}
