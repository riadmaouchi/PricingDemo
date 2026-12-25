using System.Globalization;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

namespace PricingParameters.Adapters.MarketSources;

public sealed class FredOptions
{
    public const string SectionName = "MarketSources:Fred";

    public string? ApiKey { get; set; }
}

public sealed class FredObservations(HttpClient httpClient, IOptions<FredOptions> options)
{
    public static readonly Uri BaseAddress = new("https://api.stlouisfed.org/");
    private const int LatestObservationsRead = 10;
    private const double PercentToDecimal = 100.0;

    public bool HasKey => !string.IsNullOrWhiteSpace(options.Value.ApiKey);

    public async Task<double?> FindLatestPercentageAsync(string series, CancellationToken cancellationToken)
    {
        if (!HasKey)
        {
            return null;
        }

        var address = $"fred/series/observations?series_id={series}&file_type=json&sort_order=desc&limit={LatestObservationsRead}&api_key={Uri.EscapeDataString(options.Value.ApiKey!)}";
        var published = await MarketSourceResponses.ReadOrNothingAsync(async () => await httpClient.GetFromJsonAsync<FredSeries>(address, cancellationToken) ?? new FredSeries(null));
        foreach (var observation in published?.Observations ?? [])
        {
            if (double.TryParse(observation.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var percentage))
            {
                return percentage / PercentToDecimal;
            }
        }

        return null;
    }

    private sealed record FredSeries([property: JsonPropertyName("observations")] IReadOnlyList<FredObservation>? Observations);

    private sealed record FredObservation([property: JsonPropertyName("value")] string? Value);
}
