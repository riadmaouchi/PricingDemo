namespace Quoting.Entities;

public readonly record struct MarketSample(DateTimeOffset At, decimal Price, decimal Volume);

public static class ExecutionBenchmark
{
    public static decimal? TimeWeightedPrice(IReadOnlyList<MarketSample> samples) =>
        samples.Count == 0 ? null : samples.Average(sample => sample.Price);

    public static decimal? VolumeWeightedPrice(IReadOnlyList<MarketSample> samples)
    {
        var volume = samples.Sum(sample => sample.Volume);
        return volume <= 0m ? null : samples.Sum(sample => sample.Price * sample.Volume) / volume;
    }

    public static decimal SlippageInBasisPoints(HedgeSide side, decimal averageFillPrice, decimal benchmarkPrice)
    {
        var paidAboveTheBenchmark = side == HedgeSide.Buy ? averageFillPrice - benchmarkPrice : benchmarkPrice - averageFillPrice;
        return paidAboveTheBenchmark / benchmarkPrice * 10_000m;
    }
}
