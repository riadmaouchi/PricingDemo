using BenchmarkDotNet.Attributes;
using Microsoft.Extensions.DependencyInjection;
using Orleans.Serialization;
using Quoting.Contracts;

namespace Pricing.Benchmarks;

[MemoryDiagnoser]
public class BlotterChangesBenchmarks
{
    private static readonly DateTimeOffset ExpiresAt = new(2026, 12, 19, 14, 0, 0, TimeSpan.Zero);

    private Serializer serializer = null!;
    private QuoteStreamView[] blotter = [];
    private BlotterChanges oneRequestChanged = null!;

    [Params(50, 200)]
    public int RequestCount { get; set; }

    [GlobalSetup]
    public void FillTheBlotter()
    {
        serializer = new ServiceCollection().AddSerializer().BuildServiceProvider().GetRequiredService<Serializer>();
        blotter = [.. Enumerable.Range(0, RequestCount).Select(index => new QuoteStreamView(
            Guid.NewGuid(), $"client-{index % 7}", Guid.NewGuid(), "BTC", new DateOnly(2026, 12, 25), 60_000m + index * 1_000m, "Call", 1m, "Streaming", "Automatic",
            1, 0, 100m, 105m, index, ExpiresAt, 102.5, 5m, ExpiresAt, null, null, 0, 0, null, null, null, [], "Option", []))];
        oneRequestChanged = new BlotterChanges(false, [blotter[RequestCount / 2] with { QuoteVersion = 99 }], []);
        Console.WriteLine($"// bytes per blotter change with {RequestCount} requests: whole blotter {serializer.SerializeToArray(blotter).Length}, the changed request {serializer.SerializeToArray(oneRequestChanged).Length}");
    }

    [Benchmark(Baseline = true)]
    public byte[] SendTheWholeBlotter() => serializer.SerializeToArray(blotter);

    [Benchmark]
    public byte[] SendTheRequestThatChanged() => serializer.SerializeToArray(oneRequestChanged);
}
