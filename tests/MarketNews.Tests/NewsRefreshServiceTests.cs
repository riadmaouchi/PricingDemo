using MarketNews.Adapters;
using MarketNews.Adapters.Refreshing;
using MarketNews.Entities;
using MarketNews.UseCases;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace MarketNews.Tests;

public sealed class NewsRefreshServiceTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    private readonly FakeTimeProvider clock = new(new DateTimeOffset(2026, 12, 24, 9, 0, 0, TimeSpan.Zero));
    private readonly SilentSource source = new();
    private readonly SignalledLog log = new();

    private sealed class SilentSource : IEconomicEventSource, IVenueAnnouncementSource
    {
        public bool Breaks { get; set; }

        public string Name => "silent-calendar";

        public string Venue => "silent-venue";

        public IReadOnlyList<EconomicEventKind> Kinds => [];

        public Task<IReadOnlyList<EconomicEvent>?> AnnouncedEventsAsync(CancellationToken cancellationToken) => AnswerOf<EconomicEvent>();

        public Task<IReadOnlyList<VenueAnnouncement>?> LatestAnnouncementsAsync(CancellationToken cancellationToken) => AnswerOf<VenueAnnouncement>();

        private Task<IReadOnlyList<T>?> AnswerOf<T>() => Breaks ? throw new InvalidOperationException("database away") : Task.FromResult<IReadOnlyList<T>?>(null);
    }

    private sealed class NothingKept : IEconomicCalendarStore, IVenueAnnouncementStore
    {
        public Task ReplaceUpcomingAsync(SourceReading reading, IReadOnlyList<EconomicEvent> announced, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task KeepAsync(SourceReading reading, IReadOnlyList<VenueAnnouncement> announcements, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<IReadOnlyList<EconomicEvent>> EventsAsync(DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<EconomicEvent>>([]);

        public Task<IReadOnlyList<VenueAnnouncement>> AnnouncementsSinceAsync(DateTimeOffset since, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<VenueAnnouncement>>([]);

        public Task<IReadOnlyList<SourceReading>> ReadingsAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<SourceReading>>([]);
    }

    private sealed class SignalledLog : ILogger<EconomicCalendarRefreshService>, ILogger<VenueAnnouncementsRefreshService>
    {
        private readonly System.Threading.Channels.Channel<string> lines = System.Threading.Channels.Channel.CreateUnbounded<string>();

        public Task<string> NextAsync() => lines.Reader.ReadAsync(TestContext.Current.CancellationToken).AsTask().WaitAsync(Patience, TestContext.Current.CancellationToken);

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            lines.Writer.TryWrite(formatter(state, exception));
    }

    private BackgroundService ServiceOf(bool followsVenues)
    {
        var scopes = new ServiceCollection()
            .AddSingleton<IEconomicEventSource>(source)
            .AddSingleton<IVenueAnnouncementSource>(source)
            .AddSingleton<IEconomicCalendarStore, NothingKept>()
            .AddSingleton<IVenueAnnouncementStore, NothingKept>()
            .AddSingleton<TimeProvider>(clock)
            .AddMarketNewsUseCases()
            .BuildServiceProvider()
            .GetRequiredService<IServiceScopeFactory>();
        var options = Options.Create(new MarketNewsOptions { CalendarRefreshInterval = TimeSpan.FromHours(1), AnnouncementsRefreshInterval = TimeSpan.FromHours(1) });
        return followsVenues
            ? new VenueAnnouncementsRefreshService(scopes, options, clock, log)
            : new EconomicCalendarRefreshService(scopes, options, clock, log);
    }

    [Theory]
    [InlineData(false, "silent-calendar")]
    [InlineData(true, "silent-venue")]
    public async Task News_are_read_at_start_then_at_each_interval_and_a_failed_round_never_stops_the_host(bool followsVenues, string name)
    {
        using var service = ServiceOf(followsVenues);

        await service.StartAsync(TestContext.Current.CancellationToken);
        (await log.NextAsync()).ShouldContain(name);
        source.Breaks = true;
        clock.Advance(TimeSpan.FromHours(1));
        (await log.NextAsync()).ShouldContain("deferred");
        source.Breaks = false;
        clock.Advance(TimeSpan.FromHours(1));
        (await log.NextAsync()).ShouldContain(name);
        await service.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public void Every_source_is_registered_over_its_own_site()
    {
        var services = new ServiceCollection().AddOptions().AddNewsSources().BuildServiceProvider();

        services.GetServices<IEconomicEventSource>().Select(registered => registered.Name).ShouldBe(["federal-reserve", "bureau-of-economic-analysis", "bureau-of-labor-statistics"]);
        services.GetServices<IVenueAnnouncementSource>().Select(registered => registered.Venue).ShouldBe(["Deribit", "OKX", "Bybit"]);
    }
}
