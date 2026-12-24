namespace MarketHistory.Entities;

public enum HistoryPeriodRefusal
{
    EndsBeforeItStarts,
    LongerThanAReading,
    BucketsOutOfRange,
}

public readonly record struct HistoryPeriod(DateTimeOffset From, DateTimeOffset Before)
{
    public static readonly TimeSpan LongestReading = TimeSpan.FromDays(31);

    public static HistoryPeriodRefusal? RefusalOf(DateTimeOffset from, DateTimeOffset before) =>
        before <= from ? HistoryPeriodRefusal.EndsBeforeItStarts
        : before - from > LongestReading ? HistoryPeriodRefusal.LongerThanAReading
        : null;
}
