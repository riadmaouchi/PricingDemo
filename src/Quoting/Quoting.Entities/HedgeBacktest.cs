namespace Quoting.Entities;

public readonly record struct RemainingHedge(DateTimeOffset At, decimal Units);

public sealed record HedgeBacktestReport(
    HedgeOrderRefusal? Refusal,
    HedgeOrderState? State,
    decimal Filled,
    decimal? AveragePrice,
    decimal? ArrivalPrice,
    decimal? PeriodTimeWeightedPrice,
    decimal? PeriodVolumeWeightedPrice,
    decimal? SlippageAgainstArrival,
    decimal? SlippageAgainstTimeWeightedPrice,
    decimal? SlippageAgainstVolumeWeightedPrice,
    IReadOnlyList<RemainingHedge> Remaining,
    decimal PeriodTradedVolume = 0m);

public static class HedgeBacktest
{
    public static readonly TimeSpan TradedSecondDelay = TimeSpan.FromSeconds(3);

    public static HedgeBacktestReport Run(SlicingSchedule schedule, IReadOnlyList<MarketSample> market, TimeSpan sliceInterval, IReadOnlyList<MarketSample>? tradedSeconds = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(sliceInterval, TimeSpan.Zero);
        var inTimeOrder = market.OrderBy(sample => sample.At).ToList();
        var tradedInTimeOrder = (tradedSeconds ?? []).OrderBy(second => second.At).ToList();
        if (HedgeOrder.RefusalOf(schedule, schedule.StartsAt, IsVolumeFollowed(schedule, tradedInTimeOrder)) is { } refusal)
        {
            return new HedgeBacktestReport(refusal, null, 0m, null, null, null, null, null, null, null, []);
        }

        var recordedPrices = new RecordedPrices(inTimeOrder);
        var arrivalPrice = recordedPrices.At(schedule.StartsAt);
        var order = new HedgeOrder(schedule, arrivalPrice);
        var remaining = new List<RemainingHedge>();
        var tradedDuringThePeriod = tradedInTimeOrder.Where(second => second.At >= schedule.StartsAt && second.At < schedule.EndsAt).ToList();
        var secondsSeen = 0;
        var volumeSinceLastSlice = 0m;
        for (var now = schedule.StartsAt; !order.IsOver && now <= schedule.EndsAt + HedgeOrder.ClosingWindow + sliceInterval; now += sliceInterval)
        {
            var price = recordedPrices.At(now);
            for (; secondsSeen < tradedDuringThePeriod.Count && tradedDuringThePeriod[secondsSeen].At + TradedSecondDelay <= now; secondsSeen++)
            {
                volumeSinceLastSlice += tradedDuringThePeriod[secondsSeen].Volume;
            }

            var units = order.SliceAt(now, price, volumeSinceLastSlice);
            if (units > 0m && price is { } fillPrice)
            {
                order.RecordFill(units, fillPrice);
                volumeSinceLastSlice = 0m;
            }

            remaining.Add(new RemainingHedge(now, schedule.Units - order.Filled));
        }

        var period = inTimeOrder.Where(sample => sample.At >= schedule.StartsAt && sample.At <= schedule.EndsAt).ToList();
        var timeWeighted = ExecutionBenchmark.TimeWeightedPrice(period);
        var volumeWeighted = ExecutionBenchmark.VolumeWeightedPrice(tradedDuringThePeriod);
        return new HedgeBacktestReport(
            null,
            order.State,
            order.Filled,
            order.AveragePrice,
            arrivalPrice,
            timeWeighted,
            volumeWeighted,
            SlippageAgainst(schedule.Side, order.AveragePrice, arrivalPrice),
            SlippageAgainst(schedule.Side, order.AveragePrice, timeWeighted),
            SlippageAgainst(schedule.Side, order.AveragePrice, volumeWeighted),
            remaining,
            tradedDuringThePeriod.Sum(second => second.Volume));
    }

    private static bool IsVolumeFollowed(SlicingSchedule schedule, List<MarketSample> tradedInTimeOrder) =>
        schedule.Strategy == SlicingStrategy.Pov
        && tradedInTimeOrder.Exists(second => second.At >= schedule.StartsAt - HedgeOrder.TradedVolumeLookBack && second.At < schedule.StartsAt);

    private static decimal? SlippageAgainst(HedgeSide side, decimal? averagePrice, decimal? benchmark) =>
        averagePrice is { } paid && benchmark is { } reference && reference > 0m
            ? ExecutionBenchmark.SlippageInBasisPoints(side, paid, reference)
            : null;

    private sealed class RecordedPrices(List<MarketSample> inTimeOrder)
    {
        private int seen;

        public decimal? At(DateTimeOffset now)
        {
            while (seen < inTimeOrder.Count && inTimeOrder[seen].At <= now)
            {
                seen++;
            }

            return seen > 0 && inTimeOrder[seen - 1].Price is > 0m and var quoted ? quoted : null;
        }
    }
}
