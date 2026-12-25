using System.Collections.Frozen;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using Positions.UseCases;

namespace Positions.Adapters.Settlement;

public sealed class FredOptions
{
    public const string SectionName = "Settlement:Fred";

    public string? ApiKey { get; set; }
}

public sealed class FredIndexClosingPrices(HttpClient httpClient, IOptions<FredOptions> options) : IDeliveryPrices
{
    public static readonly Uri BaseAddress = new("https://api.stlouisfed.org/");

    private static readonly FrozenDictionary<string, string> SeriesByIndex =
        new Dictionary<string, string> { ["SPX"] = "SP500" }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    public async Task<decimal?> FindAsync(string underlyingSymbol, DateOnly expiryDate, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(options.Value.ApiKey) || !SeriesByIndex.TryGetValue(underlyingSymbol, out var series))
        {
            return null;
        }

        var date = expiryDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        try
        {
            var published = await httpClient.GetFromJsonAsync<FredSeries>(
                $"fred/series/observations?series_id={series}&file_type=json&observation_start={date}&observation_end={date}&api_key={Uri.EscapeDataString(options.Value.ApiKey)}",
                cancellationToken);
            var close = published?.Observations?.FirstOrDefault(observation => observation.Date == date)?.Value;
            return decimal.TryParse(close, NumberStyles.Number, CultureInfo.InvariantCulture, out var price) ? price : null;
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException or TaskCanceledException)
        {
            return null;
        }
    }

    private sealed record FredSeries([property: JsonPropertyName("observations")] IReadOnlyList<FredObservation>? Observations);

    private sealed record FredObservation([property: JsonPropertyName("date")] string? Date, [property: JsonPropertyName("value")] string? Value);
}
