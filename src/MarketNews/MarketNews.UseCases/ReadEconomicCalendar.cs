using MarketNews.Entities;

namespace MarketNews.UseCases;

public sealed class ReadEconomicCalendar(IEnumerable<IEconomicEventSource> sources, IEconomicCalendarStore store, TimeProvider timeProvider)
{
    public async Task<EconomicCalendar> UpcomingAsync(TimeSpan horizon, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(horizon, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(horizon, EconomicCalendar.LongestHorizon);
        var now = timeProvider.GetUtcNow();
        return EconomicCalendar.Of(
            await store.EventsAsync(now, now + horizon, cancellationToken),
            sources.ToDictionary(source => source.Name, source => source.Kinds),
            await store.ReadingsAsync(cancellationToken),
            now);
    }
}
