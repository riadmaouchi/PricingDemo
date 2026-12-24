using MarketNews.Entities;

namespace MarketNews.UseCases;

public sealed record EconomicSourceRefresh(string Source, int UpcomingEvents)
{
    public bool IsRead => UpcomingEvents > 0;
}

public sealed class RefreshEconomicCalendar(IEnumerable<IEconomicEventSource> sources, IEconomicCalendarStore store, TimeProvider timeProvider)
{
    public async Task<IReadOnlyList<EconomicSourceRefresh>> RefreshAsync(CancellationToken cancellationToken)
    {
        var refreshes = new List<EconomicSourceRefresh>();
        foreach (var source in sources)
        {
            refreshes.Add(new EconomicSourceRefresh(source.Name, await RefreshAsync(source, cancellationToken)));
        }

        return refreshes;
    }

    private async Task<int> RefreshAsync(IEconomicEventSource source, CancellationToken cancellationToken)
    {
        var announced = await source.AnnouncedEventsAsync(cancellationToken);
        var now = timeProvider.GetUtcNow();
        var upcoming = (announced ?? []).Where(planned => planned.ScheduledAt > now).Distinct().ToList();
        if (upcoming.Count > 0)
        {
            await store.ReplaceUpcomingAsync(new SourceReading(source.Name, now), upcoming, cancellationToken);
        }

        return upcoming.Count;
    }
}
