namespace MarketNews.Entities;

public sealed record SourceReading(string Source, DateTimeOffset ReadAt);

public sealed record EconomicCalendar(IReadOnlyList<EconomicEvent> Events, IReadOnlyList<EconomicEventKind> UnavailableKinds)
{
    public static readonly TimeSpan LongestHorizon = TimeSpan.FromDays(92);

    public static readonly TimeSpan ReadingLifetime = TimeSpan.FromDays(2);

    public static EconomicCalendar Of(
        IEnumerable<EconomicEvent> events,
        IReadOnlyDictionary<string, IReadOnlyList<EconomicEventKind>> kindsBySource,
        IReadOnlyList<SourceReading> readings,
        DateTimeOffset now)
    {
        var followed = readings
            .Where(reading => now - reading.ReadAt <= ReadingLifetime)
            .SelectMany(reading => kindsBySource.GetValueOrDefault(reading.Source, []))
            .ToHashSet();
        return new EconomicCalendar(
            [.. events.OrderBy(planned => planned.ScheduledAt).ThenBy(planned => planned.Kind)],
            [.. kindsBySource.Values.SelectMany(kinds => kinds).Distinct().Where(kind => !followed.Contains(kind)).Order()]);
    }
}
