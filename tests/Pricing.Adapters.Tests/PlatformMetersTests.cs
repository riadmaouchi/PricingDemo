using System.Diagnostics.Metrics;
using OpenTelemetry.Metrics;
using ServiceDefaults;

namespace Pricing.Adapters.Tests;

public sealed class PlatformMetersTests
{
    [Fact]
    public void Latencies_of_the_platform_in_seconds_are_bucketed_from_a_millisecond_to_half_a_minute()
    {
        using var meter = new Meter("Quoting.Streams");

        var view = PlatformMeters.LatencyViewOf(meter.CreateHistogram<double>("quoting.refresh_delay", "s")).ShouldBeOfType<ExplicitBucketHistogramConfiguration>();

        view.Boundaries.ShouldBe([0.001, 0.0025, 0.005, 0.01, 0.025, 0.05, 0.1, 0.25, 0.5, 1, 2.5, 5, 10, 30]);
    }

    [Fact]
    public void Other_units_other_instruments_and_meters_of_others_keep_their_own_buckets()
    {
        using var platform = new Meter("Positions.Booking");
        using var foreign = new Meter("System.Net.Http");

        PlatformMeters.LatencyViewOf(platform.CreateHistogram<int>("positions.booking.legs", "{leg}")).ShouldBeNull();
        PlatformMeters.LatencyViewOf(platform.CreateHistogram<double>("positions.booking.size", "{contract}")).ShouldBeNull();
        PlatformMeters.LatencyViewOf(platform.CreateCounter<long>("positions.booking.count", "s")).ShouldBeNull();
        PlatformMeters.LatencyViewOf(foreign.CreateHistogram<double>("http.client.request.duration", "s")).ShouldBeNull();
        PlatformMeters.Names.ShouldContain("Positions.Booking");
    }
}
