using System.Text.Json;
using System.Text.Json.Serialization;
using BenchmarkDotNet.Attributes;
using Quoting.Entities;

namespace Pricing.Benchmarks;

[MemoryDiagnoser]
public class QuotingPersistenceBenchmarks
{
    private static readonly JsonSerializerOptions Journal = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    private static readonly DateTimeOffset RequestedAt = new(2026, 11, 29, 9, 0, 0, TimeSpan.Zero);

    private QuoteStreamSnapshot snapshot = null!;
    private QuoteStreamSnapshot core = null!;
    private StreamDecision latestDecision;

    [Params(10, 50, 100)]
    public int DecisionCount { get; set; }

    [GlobalSetup]
    public void QuoteARequestForALongTime()
    {
        var option = new QuotedOption(Guid.NewGuid(), "BTC", new DateOnly(2026, 12, 25), 62_000m, QuotedRight.Call);
        var decisions = Enumerable.Range(0, DecisionCount)
            .Select(index => new StreamDecision(RequestedAt.AddSeconds(index), "trader-1", StreamDecisionKind.AutomaticPricingAdjusted, $"half spread {1 + (index % 3)} t, skew {index % 5} t"))
            .ToArray();
        snapshot = new QuoteStreamSnapshot(
            Guid.NewGuid(), "client-1", "Option", [new StrategyLeg(option, 1, ClientSide.Buy)], 10m, RequestedAt, RequestedAt.AddMinutes(2),
            QuoteStreamStatus.Streaming, PricingMode.Automatic, AutomaticPricing.Default, null, null, 412, null, [], null, decisions);
        core = snapshot with { Decisions = [] };
        latestDecision = decisions[^1];
        Console.WriteLine($"// bytes per write with {DecisionCount} decisions: whole snapshot {JsonSerializer.Serialize(snapshot, Journal).Length}, journal {JsonSerializer.SerializeToUtf8Bytes(core, Journal).Length + JsonSerializer.SerializeToUtf8Bytes(latestDecision, Journal).Length}");
    }

    [Benchmark(Baseline = true)]
    public string WriteTheWholeSnapshot() => JsonSerializer.Serialize(snapshot, Journal);

    [Benchmark]
    public int AppendTheRequestAndTheLatestDecision() =>
        JsonSerializer.SerializeToUtf8Bytes(core, Journal).Length + JsonSerializer.SerializeToUtf8Bytes(latestDecision, Journal).Length;
}
