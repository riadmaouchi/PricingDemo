using System.Diagnostics.Metrics;
using Positions.Entities;

namespace Positions.Adapters;

public sealed class PositionsMetrics
{
    public const string MeterName = "Positions.Booking";

    private readonly Histogram<double> bookingDelay;
    private readonly Counter<long> reconciliations;
    private IReadOnlyDictionary<BookGapKind, int>? latestGaps;

    public PositionsMetrics(IMeterFactory meterFactory)
    {
        var meter = meterFactory.Create(MeterName);
        bookingDelay = meter.CreateHistogram<double>("positions.booking.delay", "s", "Time from the execution of a trade to its booking into the desk positions");
        reconciliations = meter.CreateCounter<long>("positions.reconciliations", description: "Reconciliations of the trades, the settled requests and the positions that went to their end");
        meter.CreateObservableGauge("positions.reconciliation.gaps", ObserveGaps, description: "Gaps the latest reconciliation found, by kind");
    }

    public void RecordBookingDelay(TimeSpan delay) => bookingDelay.Record(Math.Max(0, delay.TotalSeconds));

    public void RecordReconciliation(IReadOnlyList<BookGap> gaps)
    {
        latestGaps = Enum.GetValues<BookGapKind>().ToDictionary(kind => kind, kind => gaps.Count(gap => gap.Kind == kind));
        reconciliations.Add(1);
    }

    private IEnumerable<Measurement<int>> ObserveGaps() =>
        (latestGaps ?? new Dictionary<BookGapKind, int>()).Select(gap => new Measurement<int>(gap.Value, new KeyValuePair<string, object?>("kind", gap.Key.ToString())));
}
