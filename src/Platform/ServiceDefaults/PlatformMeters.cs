using System.Diagnostics.Metrics;
using OpenTelemetry.Metrics;

namespace ServiceDefaults;

public static class PlatformMeters
{
    public static readonly string[] Names =
    [
        "Microsoft.Orleans",
        "Pricing.Engine",
        "Quoting.Streams",
        "Positions.Booking",
        "MarketData.Feeder",
        "Gateway.Streaming",
        "Gateway.Desk",
        "PricingParameters.Changes",
        "Messaging",
        "TraderAgent",
        "TokenLedger",
    ];

    public static readonly double[] LatencyBoundariesInSeconds = [0.001, 0.0025, 0.005, 0.01, 0.025, 0.05, 0.1, 0.25, 0.5, 1, 2.5, 5, 10, 30];

    public static MetricStreamConfiguration? LatencyViewOf(Instrument instrument) =>
        instrument is Histogram<double> { Unit: "s" } && Names.Contains(instrument.Meter.Name)
            ? new ExplicitBucketHistogramConfiguration { Boundaries = LatencyBoundariesInSeconds }
            : null;
}
