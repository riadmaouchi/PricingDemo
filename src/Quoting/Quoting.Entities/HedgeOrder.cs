namespace Quoting.Entities;

public enum HedgeOrderState
{
    Working,
    Paused,
    Done,
    Cancelled,
    Expired,
}

public enum HedgeOrderAction
{
    Pause,
    Resume,
    Cancel,
}

public enum HedgeOrderRefusal
{
    NothingToHedge,
    DeadlineBeforeStart,
    DeadlinePassed,
    VolumeNotAvailable,
    ParticipationRateOutOfRange,
    NoLimitPrice,
    ShownSizeOutOfRange,
    LimitCrossesTheMarket,
}

public sealed class HedgeOrder(SlicingSchedule schedule, decimal? arrivalPrice)
{
    public const int KeptSamples = 500;
    public const decimal SmallestSlice = 0.00000001m;
    public const decimal HighestParticipationRate = 0.5m;

    public static readonly TimeSpan ClosingWindow = TimeSpan.FromMinutes(1);

    private readonly List<MarketSample> samples = [];

    public SlicingSchedule Schedule { get; } = schedule;

    public HedgeOrderState State { get; private set; } = HedgeOrderState.Working;

    public decimal Filled { get; private set; }

    public decimal FilledNotional { get; private set; }

    public decimal? ArrivalPrice { get; } = arrivalPrice;

    public IReadOnlyList<MarketSample> Samples => samples;

    public decimal? AveragePrice => Filled > 0m ? FilledNotional / Filled : null;

    public decimal? TimeWeightedPrice => ExecutionBenchmark.TimeWeightedPrice(samples);

    public bool IsOver => State is HedgeOrderState.Done or HedgeOrderState.Cancelled or HedgeOrderState.Expired;

    public IReadOnlyList<HedgeOrderAction> AllowedActions => State switch
    {
        HedgeOrderState.Working => [HedgeOrderAction.Pause, HedgeOrderAction.Cancel],
        HedgeOrderState.Paused => [HedgeOrderAction.Resume, HedgeOrderAction.Cancel],
        _ => [],
    };

    public DateTimeOffset BenchmarkPeriodEndAt(DateTimeOffset now) => now < Schedule.EndsAt ? now : Schedule.EndsAt;

    public static HedgeOrderRefusal? RefusalOf(SlicingSchedule schedule, DateTimeOffset now, bool isVolumeTraded = false, decimal? marketPrice = null) => schedule switch
    {
        { Units: <= 0m } => HedgeOrderRefusal.NothingToHedge,
        _ when schedule.EndsAt <= schedule.StartsAt => HedgeOrderRefusal.DeadlineBeforeStart,
        _ when schedule.EndsAt <= now => HedgeOrderRefusal.DeadlinePassed,
        { Strategy: SlicingStrategy.Pov, ParticipationRate: <= 0m or > HighestParticipationRate } => HedgeOrderRefusal.ParticipationRateOutOfRange,
        { Strategy: SlicingStrategy.Resting, LimitPrice: null or <= 0m } => HedgeOrderRefusal.NoLimitPrice,
        { Strategy: SlicingStrategy.Resting, ShownSize: { } shown } when shown <= 0m || shown > schedule.Units => HedgeOrderRefusal.ShownSizeOutOfRange,
        { Strategy: SlicingStrategy.Pov or SlicingStrategy.Resting } when !isVolumeTraded => HedgeOrderRefusal.VolumeNotAvailable,
        { Strategy: SlicingStrategy.Resting } when marketPrice is { } price && schedule.IsWithinLimit(price) => HedgeOrderRefusal.LimitCrossesTheMarket,
        _ => null,
    };

    public static HedgeOrder Restored(
        SlicingSchedule schedule,
        decimal? arrivalPrice,
        HedgeOrderState state,
        decimal filled,
        decimal filledNotional,
        IEnumerable<MarketSample> samples)
    {
        var order = new HedgeOrder(schedule, arrivalPrice) { State = state, Filled = filled, FilledNotional = filledNotional };
        order.samples.AddRange(samples.TakeLast(KeptSamples));
        return order;
    }

    public bool Pause() => Move(HedgeOrderState.Working, HedgeOrderState.Paused);

    public bool Resume() => Move(HedgeOrderState.Paused, HedgeOrderState.Working);

    public bool Cancel()
    {
        if (IsOver)
        {
            return false;
        }

        State = HedgeOrderState.Cancelled;
        return true;
    }

    public decimal SliceAt(DateTimeOffset now, decimal? marketPrice, decimal venueVolumeSinceLastSlice = 0m)
    {
        if (State is HedgeOrderState.Working && (Filled >= Schedule.Units || now > Schedule.EndsAt + ClosingWindow))
        {
            State = Filled >= Schedule.Units ? HedgeOrderState.Done : HedgeOrderState.Expired;
        }

        if (State is not HedgeOrderState.Working || marketPrice is not { } price)
        {
            return 0m;
        }

        samples.Add(new MarketSample(now, price, 0m));
        if (samples.Count > KeptSamples)
        {
            samples.RemoveAt(0);
        }

        var slice = decimal.Round(WantedAt(now, price, venueVolumeSinceLastSlice), 8, MidpointRounding.ToZero);
        return slice >= SmallestSlice ? slice : 0m;
    }

    private decimal WantedAt(DateTimeOffset now, decimal price, decimal venueVolumeSinceLastSlice)
    {
        if (now <= Schedule.EndsAt)
        {
            return Schedule.NextSliceUnits(now, Filled, price, venueVolumeSinceLastSlice);
        }

        return Schedule.Strategy != SlicingStrategy.Resting && Schedule.IsWithinLimit(price) ? Schedule.Units - Filled : 0m;
    }

    public void RecordFill(decimal units, decimal price)
    {
        Filled += units;
        FilledNotional += units * price;
        if (Filled >= Schedule.Units && State is HedgeOrderState.Working)
        {
            State = HedgeOrderState.Done;
        }
    }

    private bool Move(HedgeOrderState from, HedgeOrderState to)
    {
        if (State != from)
        {
            return false;
        }

        State = to;
        return true;
    }
}
