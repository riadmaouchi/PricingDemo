using System.Diagnostics.Metrics;

namespace Quoting.Grains;

public sealed class QuotingMetrics
{
    public const string MeterName = "Quoting.Streams";

    private readonly Histogram<double> refreshDelay;
    private readonly Counter<long> exposureReconciliations;
    private int? exposureGaps;

    public QuotingMetrics(IMeterFactory meterFactory)
    {
        var meter = meterFactory.Create(MeterName);
        refreshDelay = meter.CreateHistogram<double>("quoting.refresh_delay", "s", "Time from the valuation of a chain to the executable quote a request produces from it");
        exposureReconciliations = meter.CreateCounter<long>("quoting.exposure.reconciliations", description: "Comparisons of the exposure of the desk with its positions that went to their end");
        meter.CreateObservableGauge("quoting.exposure.gaps", ObserveExposureGaps, description: "Options the exposure of the desk and its positions disagree on for two comparisons in a row");
    }

    public void RecordExposureReconciliation(int lastingGaps)
    {
        exposureGaps = lastingGaps;
        exposureReconciliations.Add(1);
    }

    private IEnumerable<Measurement<int>> ObserveExposureGaps() => exposureGaps is { } gaps ? [new Measurement<int>(gaps)] : [];

    public void RecordRefreshDelay(string underlyingSymbol, TimeSpan delay) =>
        refreshDelay.Record(Math.Max(0, delay.TotalSeconds), new KeyValuePair<string, object?>("underlying", underlyingSymbol));
}
