namespace Quoting.Entities;

public enum SlicingStrategy
{
    Twap,
    Vwap,
    Pov,
    Resting,
}

public sealed record VolumeProfile(IReadOnlyList<decimal> Weights)
{
    public const int DaysRead = 5;
    public const int MostBuckets = 288;

    public static readonly TimeSpan BucketLength = TimeSpan.FromMinutes(5);

    public static int BucketsOf(TimeSpan duration) => (int)Math.Clamp(Math.Ceiling(duration / BucketLength), 1, MostBuckets);

    public static IReadOnlyList<(DateTimeOffset From, DateTimeOffset Before)> SamePeriodOfTheDaysBefore(DateTimeOffset startsAt, DateTimeOffset endsAt)
    {
        var daysCovered = Math.Max(1, (int)Math.Ceiling((endsAt - startsAt).TotalDays));
        return [.. Enumerable.Range(daysCovered, DaysRead).Select(day => (startsAt.AddDays(-day), endsAt.AddDays(-day)))];
    }

    public static VolumeProfile? Summing(IReadOnlyList<IReadOnlyList<decimal>> days)
    {
        if (days.Count == 0 || days.Any(day => day.Count != days[0].Count))
        {
            return null;
        }

        var profile = new VolumeProfile([.. Enumerable.Range(0, days[0].Count).Select(bucket => days.Sum(day => day[bucket]))]);
        return profile.IsUsable ? profile : null;
    }

    public bool IsUsable => Weights.Count > 0 && Weights.All(weight => weight >= 0m) && Weights.Sum() > 0m;

    public decimal ShareDoneAt(decimal elapsedShare)
    {
        var bounded = Math.Clamp(elapsedShare, 0m, 1m);
        var total = Weights.Sum();
        var position = bounded * Weights.Count;
        var wholeBuckets = (int)decimal.Floor(position);
        var done = Weights.Take(wholeBuckets).Sum();
        if (wholeBuckets < Weights.Count)
        {
            done += Weights[wholeBuckets] * (position - wholeBuckets);
        }

        return done / total;
    }
}

public sealed record SlicingSchedule(
    SlicingStrategy Strategy,
    HedgeSide Side,
    decimal Units,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    decimal? LimitPrice,
    decimal ParticipationRate,
    VolumeProfile? Profile,
    decimal? ShownSize = null)
{
    public decimal TargetDoneAt(DateTimeOffset now)
    {
        if (now >= EndsAt)
        {
            return Units;
        }

        if (now <= StartsAt)
        {
            return 0m;
        }

        var elapsedShare = (decimal)((now - StartsAt).TotalMilliseconds / (EndsAt - StartsAt).TotalMilliseconds);
        var shareDone = Strategy == SlicingStrategy.Vwap && Profile is { IsUsable: true } profile
            ? profile.ShareDoneAt(elapsedShare)
            : elapsedShare;
        return Units * shareDone;
    }

    public decimal NextSliceUnits(DateTimeOffset now, decimal filled, decimal marketPrice, decimal venueVolumeSinceLastSlice)
    {
        var remaining = Units - filled;
        if (Strategy == SlicingStrategy.Resting || remaining <= 0m || now < StartsAt || now > EndsAt || !IsWithinLimit(marketPrice))
        {
            return 0m;
        }

        var wanted = Strategy == SlicingStrategy.Pov
            ? ShareOf(venueVolumeSinceLastSlice)
            : TargetDoneAt(now) - filled;
        return Math.Clamp(wanted, 0m, remaining);
    }

    public decimal ClosingUnits(decimal filled, decimal marketPrice, decimal venueVolumeUntilTheDeadline)
    {
        var remaining = Math.Max(Units - filled, 0m);
        if (!IsWithinLimit(marketPrice))
        {
            return 0m;
        }

        return Strategy switch
        {
            SlicingStrategy.Resting => 0m,
            SlicingStrategy.Pov => Math.Min(ShareOf(venueVolumeUntilTheDeadline), remaining),
            _ => remaining,
        };
    }

    private decimal ShareOf(decimal venueVolume) => ParticipationRate * Math.Max(venueVolume, 0m);

    public bool IsWithinLimit(decimal marketPrice) =>
        LimitPrice is not { } limit || (Side == HedgeSide.Buy ? marketPrice <= limit : marketPrice >= limit);
}
