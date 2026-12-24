using MarketNews.Entities;
using MarketNews.UseCases;
using Microsoft.EntityFrameworkCore;

namespace MarketNews.Adapters.Persistence;

public sealed class EntityFrameworkEconomicCalendarStore(MarketNewsDbContext context) : IEconomicCalendarStore
{
    public Task ReplaceUpcomingAsync(SourceReading reading, IReadOnlyList<EconomicEvent> announced, CancellationToken cancellationToken) =>
        context.KeepWithTheNewestReadingAsync(
            reading,
            async token =>
            {
                await context.EconomicEvents.Where(planned => planned.Source == reading.Source && planned.ScheduledAt > reading.ReadAt).ExecuteDeleteAsync(token);
                context.EconomicEvents.AddRange(announced.Select(planned => new EconomicEventRecord
                {
                    Source = reading.Source,
                    Kind = planned.Kind.ToString(),
                    ScheduledAt = planned.ScheduledAt.ToUniversalTime(),
                }));
            },
            cancellationToken);

    public async Task<IReadOnlyList<EconomicEvent>> EventsAsync(DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken) =>
    [
        .. (await context.EconomicEvents.AsNoTracking().Where(planned => planned.ScheduledAt >= from && planned.ScheduledAt < before).ToListAsync(cancellationToken))
            .Select(planned => new EconomicEvent(Enum.Parse<EconomicEventKind>(planned.Kind), planned.ScheduledAt, planned.Source)),
    ];

    public Task<IReadOnlyList<SourceReading>> ReadingsAsync(CancellationToken cancellationToken) => context.AllReadingsAsync(cancellationToken);
}
