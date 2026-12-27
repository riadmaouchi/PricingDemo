namespace Quoting.Entities;

public readonly record struct MarketDay(DateOnly Day, double Spot, double VolatilityInPoints);

public sealed record MarketDayMove(DateOnly Day, MarketMove Move);

public sealed record DayOfLoss(DateOnly Day, decimal ProfitAndLoss);

public sealed record ValueAtRisk(int Days, decimal At95Percent, decimal At99Percent, decimal ExpectedShortfall, IReadOnlyList<DayOfLoss> WorstDays)
{
    public const int FewestDays = 250;
    public const int WorstDaysShown = 5;

    public static ValueAtRisk? Of(IReadOnlyList<DateOnly> days, IReadOnlyList<IReadOnlyList<decimal>> profitAndLossByUnderlying)
    {
        if (days.Count < FewestDays)
        {
            return null;
        }

        DayOfLoss[] ordered =
        [
            .. days
                .Select((day, index) => new DayOfLoss(day, profitAndLossByUnderlying.Sum(underlying => underlying[index])))
                .OrderBy(day => day.ProfitAndLoss)
                .ThenBy(day => day.Day),
        ];
        var beyond99Percent = DaysBeyond(days.Count, 1);
        return new ValueAtRisk(
            days.Count,
            LossOf(ordered[DaysBeyond(days.Count, 5) - 1].ProfitAndLoss),
            LossOf(ordered[beyond99Percent - 1].ProfitAndLoss),
            LossOf(decimal.Round(ordered.Take(beyond99Percent).Average(day => day.ProfitAndLoss), 2)),
            [.. ordered.Take(WorstDaysShown).Where(day => day.ProfitAndLoss < 0m)]);
    }

    private static int DaysBeyond(int days, int percent) => (int)Math.Ceiling(days * percent / 100m);

    private static decimal LossOf(decimal profitAndLoss) => Math.Max(0m, -profitAndLoss);
}

public static class MarketHistoryMoves
{
    public static IReadOnlyList<MarketDayMove> DayByDay(IEnumerable<MarketDay> days)
    {
        MarketDay[] ordered = [.. days.Where(IsUsable).DistinctBy(day => day.Day).OrderBy(day => day.Day)];
        return
        [
            .. ordered
                .Zip(ordered.Skip(1))
                .Where(pair => pair.Second.Day == pair.First.Day.AddDays(1))
                .Select(pair => new MarketDayMove(pair.Second.Day, new MarketMove(((pair.Second.Spot / pair.First.Spot) - 1) * 100, pair.Second.VolatilityInPoints - pair.First.VolatilityInPoints))),
        ];
    }

    public static IReadOnlyList<DateOnly> DaysKnownForAll(IEnumerable<IReadOnlyList<MarketDayMove>> underlyings)
    {
        HashSet<DateOnly>? known = null;
        foreach (var days in underlyings.Select(moves => moves.Select(move => move.Day)))
        {
            if (known is null)
            {
                known = [.. days];
            }
            else
            {
                known.IntersectWith(days);
            }
        }

        return [.. (known ?? []).Order()];
    }

    private static bool IsUsable(MarketDay day) => double.IsFinite(day.Spot) && day.Spot > 0 && double.IsFinite(day.VolatilityInPoints) && day.VolatilityInPoints > 0;
}
