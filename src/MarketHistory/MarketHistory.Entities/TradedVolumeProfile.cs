namespace MarketHistory.Entities;

public static class TradedVolumeProfile
{
    public const int MostBuckets = 500;

    public static IReadOnlyList<decimal> Of(IReadOnlyList<RecordedTradedSecond> seconds, HistoryPeriod period, int buckets)
    {
        var volumes = new decimal[buckets];
        var length = (period.Before - period.From).Ticks;
        foreach (var second in seconds.Where(second => second.StartsAt >= period.From && second.StartsAt < period.Before))
        {
            volumes[(int)((second.StartsAt - period.From).Ticks * buckets / length)] += second.Volume;
        }

        return volumes;
    }
}
