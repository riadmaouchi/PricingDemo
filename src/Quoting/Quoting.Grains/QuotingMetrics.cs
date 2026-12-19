using System.Diagnostics.Metrics;

namespace Quoting.Grains;

public sealed class QuotingMetrics
{
    public const string MeterName = "Quoting.Streams";

    private readonly Histogram<double> refreshDelay;

    public QuotingMetrics(IMeterFactory meterFactory)
    {
        var meter = meterFactory.Create(MeterName);
        refreshDelay = meter.CreateHistogram<double>("quoting.refresh_delay", "s", "Time from the valuation of a chain to the executable quote a request produces from it");
    }

    public void RecordRefreshDelay(string underlyingSymbol, TimeSpan delay) =>
        refreshDelay.Record(Math.Max(0, delay.TotalSeconds), new KeyValuePair<string, object?>("underlying", underlyingSymbol));
}
