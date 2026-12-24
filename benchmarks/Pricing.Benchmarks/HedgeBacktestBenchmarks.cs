using BenchmarkDotNet.Attributes;
using Quoting.Entities;

namespace Pricing.Benchmarks;

[MemoryDiagnoser]
public class HedgeBacktestBenchmarks
{
    private static readonly DateTimeOffset Start = new(2026, 12, 21, 0, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan LiveSliceInterval = TimeSpan.FromSeconds(10);

    private MarketSample[] market = null!;
    private SlicingSchedule schedule = null!;

    [Params(1, 24)]
    public int Hours { get; set; }

    [GlobalSetup]
    public void RecordOneSpotEachSecond()
    {
        market = [.. Enumerable.Range(0, Hours * 3_600).Select(second => new MarketSample(Start.AddSeconds(second), 60_000m + second % 500, 0m))];
        schedule = new SlicingSchedule(SlicingStrategy.Twap, HedgeSide.Buy, 50m, Start, Start.AddHours(Hours), null, 0m, null);
    }

    [Benchmark]
    public HedgeBacktestReport ReplayATwap() => HedgeBacktest.Run(schedule, market, LiveSliceInterval);
}
