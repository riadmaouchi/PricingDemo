using BenchmarkDotNet.Attributes;
using Quoting.Contracts;
using Quoting.Grains;

namespace Pricing.Benchmarks;

[MemoryDiagnoser]
public class DeskFollowingBenchmarks
{
    private static readonly DateTimeOffset Now = new(2026, 12, 29, 14, 0, 0, TimeSpan.Zero);

    private FollowedRequests followed = null!;
    private Dictionary<Guid, QuoteStreamView> seenByTheTrader = [];
    private QuoteStreamView requoted = null!;
    private int version;

    [Params(200, 2_000)]
    public int RequestCount { get; set; }

    [GlobalSetup]
    public void FollowTheRequests()
    {
        followed = new FollowedRequests();
        for (var index = 0; index < RequestCount; index++)
        {
            requoted = new QuoteStreamView(
                Guid.NewGuid(), $"client-{index % 7}", Guid.NewGuid(), "BTC", new DateOnly(2027, 1, 29), 60_000m + index, "Call", 1m, "Streaming", "Automatic",
                1, 0, 100m, 105m, index, Now.AddMinutes(2), 102.5, 5m, Now.AddMinutes(2), null, null, 0, 0, null, null, null, [], "Option", []);
            followed.Record(requoted, Now);
        }

        seenByTheTrader = followed.Snapshot();
    }

    [Benchmark]
    public int RecordAPriceAndTellOneTrader()
    {
        followed.Record(requoted with { QuoteVersion = ++version }, Now);
        followed.ForgetSettledBefore(Now - QuoteBlotterGrain.SettledStreamRetention);
        var changes = followed.ChangesSince(seenByTheTrader);
        seenByTheTrader = followed.Snapshot();
        return changes.Changed.Length;
    }

    [Benchmark]
    public int AdmitARequest() => followed.OpenStreamsOf("client-3", Now);
}
