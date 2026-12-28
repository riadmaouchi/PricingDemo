using System.Collections.Frozen;

namespace Gateway.DeskExperience;

public sealed record ScreenDelayMeasurement(string Since, double Seconds);

public sealed record GatewayTime(long UnixMilliseconds);

public static class ScreenDelayEndpoints
{
    public const string Path = "/bff/screen-delays";
    public const string ClockPath = "/bff/clock";
    public const int MaximumMeasurements = 60;
    public const double LongestPlausibleSeconds = 600;

    private static readonly FrozenSet<string> Origins = new[] { "spot", "valuation" }.ToFrozenSet(StringComparer.Ordinal);

    public static IEndpointRouteBuilder MapScreenDelayEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost(Path, Record).RequireAuthorization();
        endpoints.MapGet(ClockPath, TellTheTime).RequireAuthorization();
        return endpoints;
    }

    public static IResult TellTheTime(TimeProvider timeProvider) =>
        TypedResults.Ok(new GatewayTime(timeProvider.GetUtcNow().ToUnixTimeMilliseconds()));

    public static IResult Record(DeskExperienceMetrics metrics, ScreenDelayMeasurement?[]? measurements)
    {
        if (!AreValid(measurements))
        {
            return TypedResults.BadRequest(
                $"Between 1 and {MaximumMeasurements} delays since {string.Join(" or ", Origins.Order(StringComparer.Ordinal))}, from 0 to {LongestPlausibleSeconds} seconds.");
        }

        foreach (var measurement in measurements!.OfType<ScreenDelayMeasurement>())
        {
            metrics.Record(measurement);
        }

        return TypedResults.NoContent();
    }

    public static bool AreValid(ScreenDelayMeasurement?[]? measurements) =>
        measurements is { Length: > 0 and <= MaximumMeasurements }
        && measurements.All(measurement =>
            measurement is { Since: not null, Seconds: >= 0 and <= LongestPlausibleSeconds } && Origins.Contains(measurement.Since));
}
