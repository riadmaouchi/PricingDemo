using System.Collections.Frozen;
using System.Diagnostics.Metrics;

namespace Gateway.DeskExperience;

public sealed record WebVitalMeasurement(string Name, double Value, string Rating);

public sealed class DeskExperienceMetrics
{
    public const string MeterName = "Gateway.Desk";

    private readonly Histogram<double> webVitals;
    private readonly Histogram<double> screenDelays;

    public DeskExperienceMetrics(IMeterFactory meterFactory)
    {
        var meter = meterFactory.Create(MeterName);
        webVitals = meter.CreateHistogram<double>(
            "desk.web_vitals",
            description: "Core Web Vitals measured in the traders' browsers: milliseconds, layout shift without unit");
        screenDelays = meter.CreateHistogram<double>(
            "desk.screen_delay",
            "s",
            "Delay until a trader sees a new price, since the venue quoted its spot or since the engine valued it");
    }

    public void Record(ScreenDelayMeasurement measurement) =>
        screenDelays.Record(measurement.Seconds, new KeyValuePair<string, object?>("since", measurement.Since));

    public void Record(WebVitalMeasurement measurement) =>
        webVitals.Record(
            measurement.Value,
            new KeyValuePair<string, object?>("metric", measurement.Name),
            new KeyValuePair<string, object?>("rating", measurement.Rating));
}

public static class WebVitalEndpoints
{
    public const string Path = "/bff/web-vitals";
    public const int MaximumMeasurements = 20;
    public const double LongestPlausibleMilliseconds = 600_000;

    private static readonly FrozenSet<string> Names = new[] { "CLS", "FCP", "INP", "LCP", "TTFB" }.ToFrozenSet(StringComparer.Ordinal);
    private static readonly FrozenSet<string> Ratings = new[] { "good", "needs-improvement", "poor" }.ToFrozenSet(StringComparer.Ordinal);

    public static IEndpointRouteBuilder MapWebVitalEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost(Path, Record).RequireAuthorization();
        return endpoints;
    }

    public static IResult Record(DeskExperienceMetrics metrics, WebVitalMeasurement?[]? measurements)
    {
        if (!AreValid(measurements))
        {
            return TypedResults.BadRequest(
                $"Between 1 and {MaximumMeasurements} measurements named {string.Join(", ", Names.Order(StringComparer.Ordinal))}, rated {string.Join(", ", Ratings.Order(StringComparer.Ordinal))}, with a value from 0 to {LongestPlausibleMilliseconds}.");
        }

        foreach (var measurement in measurements!.OfType<WebVitalMeasurement>())
        {
            metrics.Record(measurement);
        }

        return TypedResults.NoContent();
    }

    public static bool AreValid(WebVitalMeasurement?[]? measurements) =>
        measurements is { Length: > 0 and <= MaximumMeasurements }
        && measurements.All(measurement =>
            measurement is not null
            && Names.Contains(measurement.Name)
            && Ratings.Contains(measurement.Rating)
            && double.IsFinite(measurement.Value)
            && measurement.Value is >= 0 and <= LongestPlausibleMilliseconds);
}
