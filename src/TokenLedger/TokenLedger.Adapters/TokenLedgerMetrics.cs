using System.Diagnostics.Metrics;
using TokenLedger.Entities;

namespace TokenLedger.Adapters;

public sealed class TokenLedgerMetrics
{
    public const string MeterName = "TokenLedger";

    private readonly Counter<long> reconciliations;
    private IReadOnlyList<LedgerGap>? latestGaps;

    public TokenLedgerMetrics(IMeterFactory meterFactory)
    {
        var meter = meterFactory.Create(MeterName);
        reconciliations = meter.CreateCounter<long>("token_ledger.reconciliations", description: "Comparisons of the token ledger with the positions that went to their end");
        meter.CreateObservableGauge("token_ledger.reconciliation.gaps", ObserveGaps, description: "Trades the token ledger and the positions disagree on, by kind");
    }

    public void RecordReconciliation(IReadOnlyList<LedgerGap> gaps)
    {
        latestGaps = gaps;
        reconciliations.Add(1);
    }

    private IEnumerable<Measurement<int>> ObserveGaps() =>
        latestGaps is { } gaps
            ? Enum.GetValues<LedgerGapKind>().Select(kind => new Measurement<int>(gaps.Count(gap => gap.Kind == kind), new KeyValuePair<string, object?>("kind", kind.ToString())))
            : [];
}
