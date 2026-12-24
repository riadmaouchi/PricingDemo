using MarketNews.Entities;
using MarketNews.UseCases;
using Microsoft.Extensions.Time.Testing;

namespace MarketNews.Tests;

public sealed class VenueNewsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 24, 9, 0, 0, TimeSpan.Zero);

    private readonly FakeTimeProvider clock = new(Now);
    private readonly KeptAnnouncements store = new();

    private sealed class KeptAnnouncements : IVenueAnnouncementStore
    {
        public List<(SourceReading Reading, IReadOnlyList<VenueAnnouncement> Announcements)> Kept { get; } = [];

        public Task KeepAsync(SourceReading reading, IReadOnlyList<VenueAnnouncement> announcements, CancellationToken cancellationToken)
        {
            Kept.Add((reading, announcements));
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<VenueAnnouncement>> AnnouncementsSinceAsync(DateTimeOffset since, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<VenueAnnouncement>>([.. Kept.SelectMany(kept => kept.Announcements).Where(announcement => announcement.PublishedAt >= since)]);

        public Task<IReadOnlyList<SourceReading>> ReadingsAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<SourceReading>>([.. Kept.Select(kept => kept.Reading)]);
    }

    private sealed record Announcing(string Venue, IReadOnlyList<VenueAnnouncement>? Announcements) : IVenueAnnouncementSource
    {
        public Task<IReadOnlyList<VenueAnnouncement>?> LatestAnnouncementsAsync(CancellationToken cancellationToken) => Task.FromResult(Announcements);
    }

    private static VenueAnnouncement Announced(string title, double hoursAgo = 1, string id = "1", string venue = "Deribit") =>
        VenueAnnouncement.Of(venue, id, title, null, Now.AddHours(-hoursAgo))!;

    [Theory]
    [InlineData("🚨 Scheduled Maintenance - Tuesday, 15 December 2026, 09:00 AM UTC", VenueAnnouncementKind.Maintenance)]
    [InlineData("OKX to Perform Scheduled Maintenance on the RFQ System on Oct 22, 2026", VenueAnnouncementKind.Maintenance)]
    [InlineData("🚨 A Postmortem of Our November 20 Derivatives Trading Outage", VenueAnnouncementKind.Incident)]
    [InlineData("Incident during the scheduled maintenance", VenueAnnouncementKind.Incident)]
    [InlineData("Service disruption", VenueAnnouncementKind.Incident)]
    [InlineData("Delisting of PNUT_USDC-PERP", VenueAnnouncementKind.Delisting)]
    [InlineData("OKX to Discontinue Weekly Expiry Dates for Coin-Margined Expiry Futures", VenueAnnouncementKind.Delisting)]
    [InlineData("🚨Tick Size Change for USDC settled SOL Options", VenueAnnouncementKind.ContractChange)]
    [InlineData("OKX to Adjust Initial and Maintenance Margin Calculations for Futures in Hedge Mode", VenueAnnouncementKind.ContractChange)]
    [InlineData("🚨 Linear USDC Perpetuals Spec Update", VenueAnnouncementKind.ContractChange)]
    public void The_title_tells_what_an_announcement_is_about(string title, VenueAnnouncementKind kind) => Announced(title).Kind.ShouldBe(kind);

    [Theory]
    [InlineData("🚨 USDC Reward Program Update")]
    [InlineData("How to buy your first Bitcoin on OKX in Europe")]
    [InlineData("Bybit to Support DYDX (DYDX) v9.11.1 Network Upgrade")]
    [InlineData("Optional reading: coincidental splitting")]
    [InlineData("🚨")]
    [InlineData("")]
    public void What_does_not_touch_trading_is_not_news(string title) =>
        VenueAnnouncement.Of("Deribit", "1", title, null, Now).ShouldBeNull();

    [Fact]
    public void A_title_loses_its_leading_symbols_and_what_exceeds_three_hundred_characters()
    {
        Announced("🚨 ⚠️ Scheduled Maintenance ").Title.ShouldBe("Scheduled Maintenance");
        Announced("Maintenance " + new string('x', 400)).Title.Length.ShouldBe(VenueAnnouncement.LongestTitle);
        Announced("Maintenance " + new string('x', 288)).Title.ShouldBe("Maintenance " + new string('x', 288));
    }

    [Theory]
    [InlineData("Delisting of BTC_USDC-PERP", true)]
    [InlineData("Delisting of BTCUSDT Perpetual Contract", true)]
    [InlineData("OKX to delist ETH, BTC and ELON", true)]
    [InlineData("Delisting of SOLUSD", true)]
    [InlineData("Delisting of SOLUSDC", true)]
    [InlineData("Delisting of SOLEUR", true)]
    [InlineData("Delisting of BTCDOMUSDT Perpetual Contract", false)]
    [InlineData("Delisting of WBTC", false)]
    [InlineData("Delisting of PNUT_USDC-PERP", false)]
    [InlineData("Scheduled Maintenance", true)]
    [InlineData("Trading outage", true)]
    public void An_announcement_concerns_the_underlyings_it_names_and_an_interruption_concerns_them_all(string title, bool concerned)
    {
        Announced(title).Concerns(["SOL", "BTC"]).ShouldBe(concerned);
        Announced(title).Concerns([]).ShouldBeTrue();
    }

    [Fact]
    public async Task Each_venue_read_is_kept_once_per_announcement_and_a_silent_one_never_stops_the_others()
    {
        var first = Announced("Scheduled Maintenance", id: "a");
        var refreshed = await new RefreshVenueAnnouncements(
            [new Announcing("Silent", null), new Announcing("Quiet", []), new Announcing("Deribit", [first, Announced("Scheduled Maintenance again", id: "a"), Announced("Outage", id: "b")])],
            store,
            clock).RefreshAsync(TestContext.Current.CancellationToken);

        refreshed.ShouldBe([new VenueAnnouncementsRefresh("Silent", false), new VenueAnnouncementsRefresh("Quiet", true), new VenueAnnouncementsRefresh("Deribit", true)]);
        store.Kept.Select(kept => kept.Reading).ShouldBe([new SourceReading("Quiet", Now), new SourceReading("Deribit", Now)]);
        store.Kept[1].Announcements.Select(announcement => announcement.SourceId).ShouldBe(["a", "b"]);
        store.Kept[1].Announcements[0].ShouldBe(first);
    }

    [Fact]
    public async Task The_news_of_the_period_come_newest_first_for_the_underlyings_asked_and_name_the_venues_not_read()
    {
        IVenueAnnouncementSource[] sources =
        [
            new Announcing("OKX", null),
            new Announcing("Bybit", null),
            new Announcing("Binance", []),
            new Announcing("Deribit", [Announced("Outage", 5, "a"), Announced("Delisting of PNUT", 3, "b"), Announced("Scheduled Maintenance", 1, "c"), Announced("Outage", 25, "d")]),
        ];
        await new RefreshVenueAnnouncements(sources, store, clock).RefreshAsync(TestContext.Current.CancellationToken);
        var reading = new ReadVenueNews(sources, store, clock);

        var news = await reading.LatestAsync(TimeSpan.FromDays(1), ["BTC"], TestContext.Current.CancellationToken);

        news.Announcements.Select(announcement => announcement.SourceId).ShouldBe(["c", "a"]);
        news.UnavailableVenues.ShouldBe(["Bybit", "OKX"]);
        clock.Advance(VenueNews.ReadingLifetime);
        (await reading.LatestAsync(TimeSpan.FromDays(1), [], TestContext.Current.CancellationToken)).UnavailableVenues.ShouldBe(["Bybit", "OKX"]);
        clock.Advance(TimeSpan.FromTicks(1));
        (await reading.LatestAsync(TimeSpan.FromDays(1), [], TestContext.Current.CancellationToken)).UnavailableVenues.ShouldBe(["Binance", "Bybit", "Deribit", "OKX"]);
    }

    [Fact]
    public async Task A_period_is_positive_and_lasts_a_month_at_most()
    {
        var reading = new ReadVenueNews([], store, clock);

        await Should.ThrowAsync<ArgumentOutOfRangeException>(() => reading.LatestAsync(TimeSpan.Zero, [], TestContext.Current.CancellationToken));
        await Should.ThrowAsync<ArgumentOutOfRangeException>(() => reading.LatestAsync(VenueNews.LongestPeriod + TimeSpan.FromTicks(1), [], TestContext.Current.CancellationToken));
        (await reading.LatestAsync(VenueNews.LongestPeriod, [], TestContext.Current.CancellationToken)).Announcements.ShouldBeEmpty();
    }
}
