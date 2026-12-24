using System.Net;
using MarketNews.Adapters.VenueSources;
using MarketNews.Entities;
using MarketNews.UseCases;

namespace MarketNews.Tests;

public sealed class VenueSourcesTests
{
    private sealed class Answering(Func<string, string?> answer) : HttpMessageHandler
    {
        public List<string> Asked { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Asked.Add(request.RequestUri!.PathAndQuery);
            return Task.FromResult(answer(request.RequestUri.Query) is { } content
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(content) }
                : new HttpResponseMessage(HttpStatusCode.TooManyRequests));
        }
    }

    private static string Recorded(string file) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Recorded", file));

    private static IVenueAnnouncementSource SourceOf(string venue, HttpMessageHandler site) => venue switch
    {
        DeribitAnnouncements.VenueName => new DeribitAnnouncements(new HttpClient(site) { BaseAddress = DeribitAnnouncements.BaseAddress }),
        OkxAnnouncements.VenueName => new OkxAnnouncements(new HttpClient(site) { BaseAddress = OkxAnnouncements.BaseAddress }),
        _ => new BybitAnnouncements(new HttpClient(site) { BaseAddress = BybitAnnouncements.BaseAddress }),
    };

    [Fact]
    public async Task Deribit_announcements_keep_what_touches_trading()
    {
        var site = new Answering(_ => Recorded("deribit-announcements.json"));

        var announcements = await SourceOf(DeribitAnnouncements.VenueName, site).LatestAnnouncementsAsync(TestContext.Current.CancellationToken);

        site.Asked.ShouldBe(["/api/v2/public/get_announcements?count=50"]);
        announcements!.Take(3).ShouldBe(
        [
            new VenueAnnouncement("Deribit", "1797518904410", VenueAnnouncementKind.Delisting, "Delisting of PNUT_USDC-PERP", null, DateTimeOffset.FromUnixTimeMilliseconds(1797518147921)),
            new VenueAnnouncement("Deribit", "1797350406947", VenueAnnouncementKind.Maintenance, "Scheduled Maintenance Spot Markets — Saturday, 19 December 2026", null, DateTimeOffset.FromUnixTimeMilliseconds(1797349985613)),
            new VenueAnnouncement("Deribit", "1797010005285", VenueAnnouncementKind.Maintenance, "Scheduled Maintenance - Tuesday, 15 December 2026, 09:00 AM UTC", null, DateTimeOffset.FromUnixTimeMilliseconds(1797009340054)),
        ]);
        announcements!.ShouldNotContain(announcement => announcement.Title.Contains("Reward", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Okx_announcements_come_from_its_trading_updates_and_its_delistings_with_their_page()
    {
        var site = new Answering(query => Recorded(query.Contains("annType=announcements-delistings", StringComparison.Ordinal) ? "okx-delistings.json" : "okx-trading-updates.json"));

        var announcements = await SourceOf(OkxAnnouncements.VenueName, site).LatestAnnouncementsAsync(TestContext.Current.CancellationToken);

        site.Asked.ShouldBe(["/api/v5/support/announcements?annType=announcements-trading-updates&page=1", "/api/v5/support/announcements?annType=announcements-delistings&page=1"]);
        announcements![0].ShouldBe(new VenueAnnouncement(
            "OKX",
            "okx-to-perform-scheduled-maintenance-on-nitro-spreads-on-dec-15-2026",
            VenueAnnouncementKind.Maintenance,
            "OKX to Perform Scheduled Maintenance on Nitro Spreads on Dec 15, 2026 (1)",
            new Uri("https://www.okx.com/en-eu/help/okx-to-perform-scheduled-maintenance-on-nitro-spreads-on-dec-15-2026"),
            DateTimeOffset.FromUnixTimeMilliseconds(1797254577398)));
        announcements.ShouldContain(announcement => announcement.Kind == VenueAnnouncementKind.Delisting && announcement.Title.Contains("KITEUSDT", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Bybit_announcements_come_from_its_maintenance_updates_and_its_delistings_with_their_page()
    {
        var site = new Answering(query => Recorded(query.Contains("type=delistings", StringComparison.Ordinal) ? "bybit-delistings.json" : "bybit-maintenance-updates.json"));

        var announcements = await SourceOf(BybitAnnouncements.VenueName, site).LatestAnnouncementsAsync(TestContext.Current.CancellationToken);

        site.Asked.ShouldBe(["/v5/announcements/index?locale=en-US&type=maintenance_updates&limit=50", "/v5/announcements/index?locale=en-US&type=delistings&limit=50"]);
        announcements!.ShouldContain(new VenueAnnouncement(
            "Bybit",
            "bybit-to-delist-2-trading-pair-s-on-dec-31-2026--artdd1d1c188a61",
            VenueAnnouncementKind.Delisting,
            "Bybit to Delist 2 Trading Pair(s) on Dec 31, 2026",
            new Uri("https://announcements.bybit.com/en-US/article/bybit-to-delist-2-trading-pair-s-on-dec-31-2026--artdd1d1c188a61/"),
            DateTimeOffset.FromUnixTimeMilliseconds(1798099203000)));
        announcements!.ShouldNotContain(announcement => announcement.Title.Contains("Network Upgrade", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Deribit")]
    [InlineData("OKX")]
    [InlineData("Bybit")]
    public async Task A_venue_that_refuses_or_answers_something_else_is_unavailable(string venue)
    {
        foreach (var content in new[] { null, "<html>", "{}", """{"code":"50011","data":[],"result":{}}""" })
        {
            (await SourceOf(venue, new Answering(_ => content)).LatestAnnouncementsAsync(TestContext.Current.CancellationToken)).ShouldBeNull();
        }
    }

    [Theory]
    [InlineData("https://www.okx.com/help/a", true)]
    [InlineData("https://okx.com/help/a", true)]
    [InlineData("http://www.okx.com/help/a", false)]
    [InlineData("https://okx.com.example.org/help/a", false)]
    [InlineData("https://fakeokx.com/help/a", false)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("/help/a", false)]
    [InlineData(null, false)]
    public void A_link_is_kept_only_on_the_site_of_its_venue(string? address, bool kept) =>
        (VenueLinks.On("okx.com", address) is not null).ShouldBe(kept);
}
