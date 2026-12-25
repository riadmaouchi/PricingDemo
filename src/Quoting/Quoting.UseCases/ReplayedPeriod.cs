namespace Quoting.UseCases;

public readonly record struct ReplayedPeriod(DateTimeOffset From, DateTimeOffset Before)
{
    public TimeSpan Duration => Before - From;

    public static IReadOnlyList<ReplayedPeriod> Joined(IEnumerable<ReplayedPeriod> periods)
    {
        var joined = new List<ReplayedPeriod>();
        foreach (var period in periods.OrderBy(period => period.From))
        {
            if (joined.Count > 0 && period.From <= joined[^1].Before)
            {
                joined[^1] = joined[^1] with { Before = period.Before > joined[^1].Before ? period.Before : joined[^1].Before };
                continue;
            }

            joined.Add(period);
        }

        return joined;
    }

    public IEnumerable<ReplayedPeriod> SplitInto(TimeSpan longest)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(longest, TimeSpan.Zero);
        for (var start = From; start < Before; start += longest)
        {
            yield return new ReplayedPeriod(start, start + longest < Before ? start + longest : Before);
        }
    }
}
