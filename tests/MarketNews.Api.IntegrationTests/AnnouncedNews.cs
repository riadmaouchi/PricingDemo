using MarketNews.Entities;
using MarketNews.UseCases;

namespace MarketNews.Api.IntegrationTests;

public sealed class AnnouncedNews : IEconomicEventSource, IVenueAnnouncementSource
{
    public const string Source = "announced";

    public string Name => Source;

    public string Venue => Source;

    public IReadOnlyList<EconomicEventKind> Kinds { get; } = [EconomicEventKind.CentralBankDecision, EconomicEventKind.Inflation];

    public IReadOnlyList<EconomicEvent>? Events { get; set; }

    public IReadOnlyList<VenueAnnouncement>? Announcements { get; set; }

    public Task<IReadOnlyList<EconomicEvent>?> AnnouncedEventsAsync(CancellationToken cancellationToken) => Task.FromResult(Events);

    public Task<IReadOnlyList<VenueAnnouncement>?> LatestAnnouncementsAsync(CancellationToken cancellationToken) => Task.FromResult(Announcements);
}
