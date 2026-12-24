using MarketNews.Entities;
using MarketNews.UseCases;
using Microsoft.Extensions.Time.Testing;

namespace MarketNews.Tests;

public sealed class EconomicCalendarTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 4, 9, 0, 0, TimeSpan.Zero);

    private readonly FakeTimeProvider clock = new(Now);
    private readonly KeptCalendar store = new();

    private sealed class KeptCalendar : IEconomicCalendarStore
    {
        public List<(SourceReading Reading, IReadOnlyList<EconomicEvent> Announced)> Replaced { get; } = [];

        public Task ReplaceUpcomingAsync(SourceReading reading, IReadOnlyList<EconomicEvent> announced, CancellationToken cancellationToken)
        {
            Replaced.Add((reading, announced));
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<EconomicEvent>> EventsAsync(DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<EconomicEvent>>([.. Replaced.SelectMany(source => source.Announced).Where(planned => planned.ScheduledAt >= from && planned.ScheduledAt < before)]);

        public Task<IReadOnlyList<SourceReading>> ReadingsAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<SourceReading>>([.. Replaced.Select(source => source.Reading)]);
    }

    private sealed record Announcing(string Name, IReadOnlyList<EconomicEventKind> Kinds, IReadOnlyList<EconomicEvent>? Events) : IEconomicEventSource
    {
        public Task<IReadOnlyList<EconomicEvent>?> AnnouncedEventsAsync(CancellationToken cancellationToken) => Task.FromResult(Events);
    }

    private static EconomicEvent Planned(EconomicEventKind kind, double inHours, string source = "bank") => new(kind, Now.AddHours(inHours), source);

    private Task<IReadOnlyList<EconomicSourceRefresh>> RefreshAsync(params IEconomicEventSource[] sources) =>
        new RefreshEconomicCalendar(sources, store, clock).RefreshAsync(TestContext.Current.CancellationToken);

    [Fact]
    public async Task A_period_is_read_with_what_is_already_over_and_is_at_most_as_long_as_the_calendar()
    {
        var token = TestContext.Current.CancellationToken;
        var over = Planned(EconomicEventKind.Inflation, -1);
        await store.ReplaceUpcomingAsync(new SourceReading("bank", Now), [over, Planned(EconomicEventKind.Inflation, 5)], token);
        var calendar = new ReadEconomicCalendar([], store, clock);

        (await calendar.ScheduledAsync(Now.AddHours(-2), Now.AddHours(2), token)).ShouldBe([over]);
        await Should.NotThrowAsync(() => calendar.ScheduledAsync(Now, Now + EconomicCalendar.LongestHorizon, token));
        await Should.ThrowAsync<ArgumentOutOfRangeException>(() => calendar.ScheduledAsync(Now, Now, token));
        await Should.ThrowAsync<ArgumentOutOfRangeException>(() => calendar.ScheduledAsync(Now, Now + EconomicCalendar.LongestHorizon + TimeSpan.FromTicks(1), token));
    }

    [Fact]
    public async Task What_a_source_announces_replaces_what_it_had_announced_and_what_is_past_is_left_alone()
    {
        var decision = Planned(EconomicEventKind.CentralBankDecision, 48);

        var refreshed = await RefreshAsync(new Announcing(
            "bank", [EconomicEventKind.CentralBankDecision], [Planned(EconomicEventKind.CentralBankDecision, -1), Planned(EconomicEventKind.CentralBankDecision, 0), decision, decision]));

        refreshed.ShouldBe([new EconomicSourceRefresh("bank", 1)]);
        refreshed[0].IsRead.ShouldBeTrue();
        var replaced = store.Replaced.ShouldHaveSingleItem();
        replaced.Reading.ShouldBe(new SourceReading("bank", Now));
        replaced.Announced.ShouldBe([decision]);
    }

    [Fact]
    public async Task A_source_that_does_not_answer_or_announces_nothing_ahead_keeps_what_is_known_and_never_stops_the_others()
    {
        var refreshed = await RefreshAsync(
            new Announcing("silent", [EconomicEventKind.Inflation], null),
            new Announcing("empty", [EconomicEventKind.Employment], []),
            new Announcing("past", [EconomicEventKind.GrossDomesticProduct], [Planned(EconomicEventKind.GrossDomesticProduct, -5)]),
            new Announcing("bank", [EconomicEventKind.CentralBankDecision], [Planned(EconomicEventKind.CentralBankDecision, 5)]));

        refreshed.Select(refresh => (refresh.Source, refresh.IsRead)).ShouldBe([("silent", false), ("empty", false), ("past", false), ("bank", true)]);
        store.Replaced.ShouldHaveSingleItem().Reading.Source.ShouldBe("bank");
    }

    [Fact]
    public async Task The_calendar_gives_what_comes_within_the_horizon_in_order_and_names_what_it_cannot_follow()
    {
        IEconomicEventSource[] sources =
        [
            new Announcing("bank", [EconomicEventKind.CentralBankPressConference, EconomicEventKind.CentralBankDecision],
            [
                Planned(EconomicEventKind.CentralBankPressConference, 10), Planned(EconomicEventKind.CentralBankDecision, 10), Planned(EconomicEventKind.CentralBankDecision, 2), Planned(EconomicEventKind.CentralBankDecision, 24),
            ]),
            new Announcing("labor", [EconomicEventKind.Employment, EconomicEventKind.Inflation], null),
        ];
        await RefreshAsync(sources);
        var reading = new ReadEconomicCalendar(sources, store, clock);

        var calendar = await reading.UpcomingAsync(TimeSpan.FromHours(24), TestContext.Current.CancellationToken);

        calendar.Events.Select(planned => (planned.Kind, (planned.ScheduledAt - Now).TotalHours)).ShouldBe(
        [
            (EconomicEventKind.CentralBankDecision, 2),
            (EconomicEventKind.CentralBankDecision, 10),
            (EconomicEventKind.CentralBankPressConference, 10),
        ]);
        calendar.UnavailableKinds.ShouldBe([EconomicEventKind.Inflation, EconomicEventKind.Employment]);
    }

    [Fact]
    public async Task A_source_not_read_for_more_than_two_days_is_no_longer_followed()
    {
        IEconomicEventSource[] sources = [new Announcing("bank", [EconomicEventKind.CentralBankDecision], [Planned(EconomicEventKind.CentralBankDecision, 100)])];
        await RefreshAsync(sources);
        var reading = new ReadEconomicCalendar(sources, store, clock);

        clock.Advance(EconomicCalendar.ReadingLifetime);
        (await reading.UpcomingAsync(TimeSpan.FromDays(10), TestContext.Current.CancellationToken)).UnavailableKinds.ShouldBeEmpty();
        clock.Advance(TimeSpan.FromTicks(1));
        var stale = await reading.UpcomingAsync(TimeSpan.FromDays(10), TestContext.Current.CancellationToken);

        stale.UnavailableKinds.ShouldBe([EconomicEventKind.CentralBankDecision]);
        stale.Events.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task A_horizon_is_positive_and_lasts_a_quarter_at_most()
    {
        var reading = new ReadEconomicCalendar([], store, clock);

        await Should.ThrowAsync<ArgumentOutOfRangeException>(() => reading.UpcomingAsync(TimeSpan.Zero, TestContext.Current.CancellationToken));
        await Should.ThrowAsync<ArgumentOutOfRangeException>(() => reading.UpcomingAsync(EconomicCalendar.LongestHorizon + TimeSpan.FromTicks(1), TestContext.Current.CancellationToken));
        (await reading.UpcomingAsync(EconomicCalendar.LongestHorizon, TestContext.Current.CancellationToken)).Events.ShouldBeEmpty();
    }
}
