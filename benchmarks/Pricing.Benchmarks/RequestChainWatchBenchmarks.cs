using BenchmarkDotNet.Attributes;
using Microsoft.Extensions.DependencyInjection;
using Orleans.Serialization;
using Pricing.Contracts;

namespace Pricing.Benchmarks;

[MemoryDiagnoser]
public class RequestChainWatchBenchmarks
{
    private Serializer serializer = null!;
    private OptionChainTheoreticalValuesUpdate update = null!;
    private Guid[] legs = [];

    [Params(200, 1_000)]
    public int OptionCount { get; set; }

    [GlobalSetup]
    public void ValueAWholeChain()
    {
        serializer = new ServiceCollection().AddSerializer().BuildServiceProvider().GetRequiredService<Serializer>();
        var ids = Enumerable.Range(0, OptionCount).Select(_ => Guid.NewGuid()).ToArray();
        double[] Column(double value) => [.. Enumerable.Repeat(value, OptionCount)];
        var values = new OptionTheoreticalValueColumns(
            ids, [.. Enumerable.Repeat(OptionRightCode.Call, OptionCount)], Column(60_000), Column(2_400), Column(0.5), Column(0.0001), Column(30), Column(-12), Column(4),
            Column(2_390), Column(2_410), Column(0.54), Column(0.55), Column(0.56), Column(0.55), Column(5), Column(3), Column(2), Column(0.55),
            [.. Enumerable.Repeat(1, OptionCount)], [.. Enumerable.Repeat(2, OptionCount)], Column(2_400), Column(0.55));
        update = new OptionChainTheoreticalValuesUpdate("BTC", new DateOnly(2026, 12, 25), 41, DateTimeOffset.UnixEpoch, 60_000, DateTimeOffset.UnixEpoch, 3, false, false, values, 0.55, 60_180);
        legs = [ids[OptionCount / 2]];
        Console.WriteLine($"// bytes per update with {OptionCount} options: whole chain {serializer.SerializeToArray(update).Length}, the leg of a request {serializer.SerializeToArray(update with { Values = update.Values.Only(legs) }).Length}");
    }

    [Benchmark(Baseline = true)]
    public byte[] SendTheWholeChainToARequest() => serializer.SerializeToArray(update);

    [Benchmark]
    public byte[] SendOnlyTheLegsOfTheRequest() => serializer.SerializeToArray(update with { Values = update.Values.Only(legs) });
}
