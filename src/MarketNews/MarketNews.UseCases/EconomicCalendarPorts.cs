using MarketNews.Entities;

namespace MarketNews.UseCases;

public interface IEconomicEventSource
{
    string Name { get; }

    IReadOnlyList<EconomicEventKind> Kinds { get; }

    Task<IReadOnlyList<EconomicEvent>?> AnnouncedEventsAsync(CancellationToken cancellationToken);
}

public interface IEconomicCalendarStore
{
    Task ReplaceUpcomingAsync(SourceReading reading, IReadOnlyList<EconomicEvent> announced, CancellationToken cancellationToken);

    Task<IReadOnlyList<EconomicEvent>> EventsAsync(DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken);

    Task<IReadOnlyList<SourceReading>> ReadingsAsync(CancellationToken cancellationToken);
}
