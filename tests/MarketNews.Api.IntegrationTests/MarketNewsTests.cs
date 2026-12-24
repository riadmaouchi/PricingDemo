using System.Net;
using System.Net.Http.Headers;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Grpc.Core.Interceptors;
using Grpc.Net.Client;
using MarketNews.Adapters.Persistence;
using MarketNews.Contracts.Grpc;
using MarketNews.Entities;
using MarketNews.UseCases;
using Microsoft.Extensions.DependencyInjection;

namespace MarketNews.Api.IntegrationTests;

public sealed class MarketNewsTests(MarketNewsApiFactory factory) : IClassFixture<MarketNewsApiFactory>, IAsyncLifetime
{
    private static readonly DateTimeOffset Now = AtTheMinute(TestClock.Current.GetUtcNow());

    public ValueTask InitializeAsync() => new(factory.ResetDatabaseAsync());

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private sealed record EventRead(string Kind, DateTimeOffset ScheduledAt, string Source);

    private sealed record CalendarRead(EventRead[] Events, string[] UnavailableKinds);

    private sealed record AnnouncementRead(string Venue, string Kind, string Title, string? Link, DateTimeOffset PublishedAt);

    private sealed record NewsRead(AnnouncementRead[] Announcements, string[] UnavailableVenues);

    private static DateTimeOffset AtTheMinute(DateTimeOffset instant) => new(instant.Year, instant.Month, instant.Day, instant.Hour, instant.Minute, 0, TimeSpan.Zero);

    private static EconomicEvent Planned(EconomicEventKind kind, double inDays) => new(kind, Now.AddDays(inDays), AnnouncedNews.Source);

    private static VenueAnnouncement Published(string id, string title, double daysAgo, string? link = null) =>
        VenueAnnouncement.Of(AnnouncedNews.Source, id, title, link is null ? null : new Uri(link), Now.AddDays(-daysAgo))!;

    private HttpClient TraderWithScopes(params string[] scopes)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestAccessTokens.IssueFor(scopes));
        return client;
    }

    private async Task WithinAScopeAsync(Func<IServiceProvider, Task> act)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        await act(scope.ServiceProvider);
    }

    private Task RefreshCalendarAsync() => WithinAScopeAsync(services => services.GetRequiredService<RefreshEconomicCalendar>().RefreshAsync(TestContext.Current.CancellationToken));

    private Task RefreshAnnouncementsAsync() => WithinAScopeAsync(services => services.GetRequiredService<RefreshVenueAnnouncements>().RefreshAsync(TestContext.Current.CancellationToken));

    private Task<CalendarRead?> CalendarAsync(string query = "") =>
        TraderWithScopes("market-news.read").GetFromJsonAsync<CalendarRead>($"/v1/economic-events{query}", TestContext.Current.CancellationToken);

    private Task<NewsRead?> NewsAsync(string query = "") =>
        TraderWithScopes("market-news.read").GetFromJsonAsync<NewsRead>($"/v1/venue-announcements{query}", TestContext.Current.CancellationToken);

    private EconomicCalendarService.EconomicCalendarServiceClient EngineWithScopes(params string[] scopes)
    {
        var channel = GrpcChannel.ForAddress(factory.Server.BaseAddress, new GrpcChannelOptions { HttpHandler = factory.Server.CreateHandler() });
        var token = TestAccessTokens.IssueFor(scopes);
        return new EconomicCalendarService.EconomicCalendarServiceClient(channel.Intercept(metadata =>
        {
            metadata.Add("Authorization", $"Bearer {token}");
            return metadata;
        }));
    }

    private static ListScheduledEventsRequest Between(DateTimeOffset from, DateTimeOffset before) =>
        new() { From = Timestamp.FromDateTimeOffset(from), Before = Timestamp.FromDateTimeOffset(before) };

    [Fact]
    public async Task The_engine_reads_the_events_of_a_period_the_ones_just_over_included()
    {
        var token = TestContext.Current.CancellationToken;
        await WithinAScopeAsync(async services =>
        {
            var store = services.GetRequiredService<IEconomicCalendarStore>();
            await store.ReplaceUpcomingAsync(
                new SourceReading(AnnouncedNews.Source, Now.AddHours(-2)),
                [Planned(EconomicEventKind.Inflation, -1d / 24), Planned(EconomicEventKind.CentralBankDecision, 1), Planned(EconomicEventKind.CentralBankDecision, 3)],
                token);
        });

        var scheduled = await EngineWithScopes("market-news.read").ListScheduledEventsAsync(Between(Now.AddHours(-2), Now.AddDays(2)), cancellationToken: token);

        scheduled.Events.Select(planned => (planned.Kind, planned.ScheduledAt.ToDateTimeOffset())).ShouldBe([("Inflation", Now.AddHours(-1)), ("CentralBankDecision", Now.AddDays(1))], ignoreOrder: true);
    }

    [Fact]
    public async Task The_engine_is_refused_without_the_scope_or_for_a_period_nobody_can_read()
    {
        var token = TestContext.Current.CancellationToken;
        var engine = EngineWithScopes("market-news.read");

        (await Should.ThrowAsync<RpcException>(async () => await EngineWithScopes("instruments.read").ListScheduledEventsAsync(Between(Now, Now.AddDays(1)), cancellationToken: token)))
            .StatusCode.ShouldBe(StatusCode.PermissionDenied);
        foreach (var refused in new[] { new ListScheduledEventsRequest(), Between(Now, Now), Between(Now, Now.AddDays(93)) })
        {
            (await Should.ThrowAsync<RpcException>(async () => await engine.ListScheduledEventsAsync(refused, cancellationToken: token))).StatusCode.ShouldBe(StatusCode.InvalidArgument);
        }
    }

    [Fact]
    public async Task A_moved_release_replaces_the_one_announced_before()
    {
        factory.Announced.Events = [Planned(EconomicEventKind.Inflation, 2), Planned(EconomicEventKind.CentralBankDecision, 3), Planned(EconomicEventKind.CentralBankDecision, 20)];
        await RefreshCalendarAsync();
        factory.Announced.Events = [Planned(EconomicEventKind.Inflation, 4), Planned(EconomicEventKind.CentralBankDecision, 3), Planned(EconomicEventKind.CentralBankDecision, 20)];
        await RefreshCalendarAsync();

        var week = await CalendarAsync();
        var month = await CalendarAsync("?days=30");

        week!.Events.Select(planned => (planned.Kind, planned.ScheduledAt, planned.Source)).ShouldBe(
        [
            ("CentralBankDecision", Now.AddDays(3), AnnouncedNews.Source),
            ("Inflation", Now.AddDays(4), AnnouncedNews.Source),
        ]);
        week.UnavailableKinds.ShouldBeEmpty();
        month!.Events.Length.ShouldBe(3);
    }

    [Fact]
    public async Task A_source_never_read_is_named_and_one_that_stops_answering_keeps_what_is_known()
    {
        (await CalendarAsync())!.UnavailableKinds.ShouldBe(["CentralBankDecision", "Inflation"]);
        (await NewsAsync())!.UnavailableVenues.ShouldBe([AnnouncedNews.Source]);

        factory.Announced.Events = [Planned(EconomicEventKind.Inflation, 2)];
        await RefreshCalendarAsync();
        factory.Announced.Events = null;
        await RefreshCalendarAsync();

        (await CalendarAsync())!.Events.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Replicas_reading_the_same_news_at_once_keep_it_once()
    {
        factory.Announced.Events = [Planned(EconomicEventKind.Inflation, 2), Planned(EconomicEventKind.CentralBankDecision, 3)];
        factory.Announced.Announcements = [Published("a", "Scheduled Maintenance", 1), Published("b", "Trading outage", 2)];

        await Task.WhenAll(Enumerable.Range(0, 8).SelectMany(_ => new[] { RefreshCalendarAsync(), RefreshAnnouncementsAsync() }));

        (await CalendarAsync())!.Events.Length.ShouldBe(2);
        (await NewsAsync())!.Announcements.Select(announcement => announcement.Title).ShouldBe(["Scheduled Maintenance", "Trading outage"]);
    }

    [Fact]
    public async Task An_older_reading_arriving_late_never_brings_back_what_a_newer_one_replaced()
    {
        var token = TestContext.Current.CancellationToken;
        await WithinAScopeAsync(async services =>
        {
            var store = services.GetRequiredService<IEconomicCalendarStore>();
            await store.ReplaceUpcomingAsync(new SourceReading(AnnouncedNews.Source, Now.AddMinutes(1)), [Planned(EconomicEventKind.Inflation, 4)], token);
            await store.ReplaceUpcomingAsync(new SourceReading(AnnouncedNews.Source, Now), [Planned(EconomicEventKind.Inflation, 2)], token);
        });

        (await CalendarAsync())!.Events.ShouldHaveSingleItem().ScheduledAt.ShouldBe(Now.AddDays(4));
    }

    [Fact]
    public async Task Announcements_are_corrected_in_place_and_read_for_the_underlyings_asked()
    {
        const string link = "https://www.okx.com/help/a";
        factory.Announced.Announcements = [Published("a", "Scheduled Maintenance at 08:00", 1, link), Published("b", "Delisting of BTCUSDT", 2), Published("c", "Delisting of PNUTUSDT", 3), Published("d", "Trading outage", 20)];
        await RefreshAnnouncementsAsync();
        factory.Announced.Announcements = [Published("a", "Scheduled Maintenance at 09:00", 1, link)];
        await RefreshAnnouncementsAsync();

        var ofBitcoin = await NewsAsync("?underlying=btc&underlying=ETH");
        var all = await NewsAsync("?days=31");

        ofBitcoin!.Announcements.Select(read => (read.Venue, read.Kind, read.Title, read.Link, read.PublishedAt)).ShouldBe(
        [
            (AnnouncedNews.Source, "Maintenance", "Scheduled Maintenance at 09:00", link, Now.AddDays(-1)),
            (AnnouncedNews.Source, "Delisting", "Delisting of BTCUSDT", null, Now.AddDays(-2)),
        ]);
        ofBitcoin.UnavailableVenues.ShouldBeEmpty();
        all!.Announcements.Length.ShouldBe(4);
    }

    [Fact]
    public async Task Announcements_older_than_the_retention_are_forgotten()
    {
        var token = TestContext.Current.CancellationToken;
        var kept = EntityFrameworkVenueAnnouncementStore.Retention.TotalDays;
        await WithinAScopeAsync(async services =>
        {
            var store = services.GetRequiredService<IVenueAnnouncementStore>();
            await store.KeepAsync(new SourceReading(AnnouncedNews.Source, Now.AddDays(-2)), [Published("old", "Trading outage", kept + 1), Published("recent", "Trading outage", kept - 1)], token);
            (await store.AnnouncementsSinceAsync(Now.AddDays(-2 * kept), token)).Count.ShouldBe(2);
            await store.KeepAsync(new SourceReading(AnnouncedNews.Source, Now), [Published("old", "Trading outage", kept + 1)], token);

            (await store.AnnouncementsSinceAsync(Now.AddDays(-2 * kept), token)).ShouldHaveSingleItem().SourceId.ShouldBe("recent");
        });
    }

    [Theory]
    [InlineData("economic-events?days=0")]
    [InlineData("economic-events?days=93")]
    [InlineData("venue-announcements?days=32")]
    public async Task A_period_out_of_range_is_refused(string request)
    {
        var refused = await TraderWithScopes("market-news.read").GetAsync(new Uri($"/v1/{request}", UriKind.Relative), TestContext.Current.CancellationToken);

        refused.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData("economic-events")]
    [InlineData("venue-announcements")]
    public async Task News_are_read_only_with_their_scope(string request)
    {
        var address = new Uri($"/v1/{request}", UriKind.Relative);

        (await TraderWithScopes("positions.read").GetAsync(address, TestContext.Current.CancellationToken)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await factory.CreateClient().GetAsync(address, TestContext.Current.CancellationToken)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }
}
