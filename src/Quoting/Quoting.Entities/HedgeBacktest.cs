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
    IReadOnlyList<RemainingHedge> Remaining);

public static class HedgeBacktest
{
    public static HedgeBacktestReport Run(SlicingSchedule schedule, IReadOnlyList<MarketSample> market, TimeSpan sliceInterval)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(sliceInterval, TimeSpan.Zero);
        var inTimeOrder = market.OrderBy(sample => sample.At).ToList();
        if (HedgeOrder.RefusalOf(schedule, schedule.StartsAt) is { } refusal)
        {
            return new HedgeBacktestReport(refusal, null, 0m, null, null, null, null, null, null, null, []);
        }

        var arrivalPrice = PriceAt(inTimeOrder, schedule.StartsAt);
        var order = new HedgeOrder(schedule, arrivalPrice);
        var remaining = new List<RemainingHedge>();
        for (var now = schedule.StartsAt; !order.IsOver && now <= schedule.EndsAt + HedgeOrder.ClosingWindow + sliceInterval; now += sliceInterval)
        {
            var price = PriceAt(inTimeOrder, now);
            var units = order.SliceAt(now, price);
            if (units > 0m && price is { } fillPrice)
            {
                order.RecordFill(units, fillPrice);
            }

            remaining.Add(new RemainingHedge(now, schedule.Units - order.Filled));
        }

        var period = inTimeOrder.Where(sample => sample.At >= schedule.StartsAt && sample.At <= schedule.EndsAt).ToList();
        var timeWeighted = ExecutionBenchmark.TimeWeightedPrice(period);
        var volumeWeighted = ExecutionBenchmark.VolumeWeightedPrice(period);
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
            remaining);
    }

    private static decimal? PriceAt(List<MarketSample> inTimeOrder, DateTimeOffset now) =>
        inTimeOrder.LastOrDefault(sample => sample.At <= now) is { Price: > 0m } sample ? sample.Price : null;

    private static decimal? SlippageAgainst(HedgeSide side, decimal? averagePrice, decimal? benchmark) =>
        averagePrice is { } paid && benchmark is { } reference && reference > 0m
            ? ExecutionBenchmark.SlippageInBasisPoints(side, paid, reference)
            : null;
}
