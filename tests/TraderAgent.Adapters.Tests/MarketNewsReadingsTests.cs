using System.Net;
using System.Text;
using NSubstitute;
using TraderAgent.Adapters.Readings;

namespace TraderAgent.Adapters.Tests;

public sealed class MarketNewsReadingsTests
{
    private sealed class NewsAnswering(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public string? Asked { get; private set; }

        public string? Authorization { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Asked = request.RequestUri!.PathAndQuery;
            Authorization = request.Headers.Authorization?.ToString();
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }

    private static MarketNewsReadings Over(NewsAnswering news)
    {
        var clients = Substitute.For<IHttpClientFactory>();
        clients.CreateClient(MarketNewsReadings.Service).Returns(_ => new HttpClient(news) { BaseAddress = new Uri("http://market-news-api") });
        var trader = Substitute.For<ISignedInTrader>();
        trader.AccessToken.Returns("token-of-ada");
        return new MarketNewsReadings(clients, trader);
    }

    [Theory]
    [InlineData(7, 7)]
    [InlineData(0, 1)]
    [InlineData(400, 92)]
    public async Task The_calendar_is_read_with_the_token_of_the_trader_within_the_days_the_service_accepts(int days, int asked)
    {
        var news = new NewsAnswering(HttpStatusCode.OK, """{"events":[{"kind":"Inflation","scheduledAt":"2027-01-13T13:30:00Z","source":"fred"}],"unavailableKinds":["Employment"]}""");

        var calendar = await Over(news).DescribeEconomicCalendarAsync(days, TestContext.Current.CancellationToken);

        news.Asked.ShouldBe($"/v1/economic-events?days={asked}");
        news.Authorization.ShouldBe("Bearer token-of-ada");
        calendar.Events.ShouldBe([new EconomicEventLine("Inflation", new DateTimeOffset(2027, 1, 13, 13, 30, 0, TimeSpan.Zero), "fred")]);
        calendar.UnavailableKinds.ShouldBe(["Employment"]);
    }

    [Theory]
    [InlineData(" btc ", 3, "/v1/venue-announcements?underlying=BTC&days=3")]
    [InlineData("eth&days=9", 40, "/v1/venue-announcements?underlying=ETH%26DAYS%3D9&days=31")]
    public async Task Announcements_are_asked_for_one_underlying_and_bounded(string underlying, int days, string asked)
    {
        var lines = string.Join(',', Enumerable.Repeat("""{"venue":"deribit","kind":"Maintenance","title":"Maintenance","link":null,"publishedAt":"2026-12-24T08:00:00Z"}""", 51));
        var news = new NewsAnswering(HttpStatusCode.OK, $$"""{"announcements":[{{lines}}],"unavailableVenues":["bybit"]}""");

        var reading = await Over(news).DescribeVenueAnnouncementsAsync(underlying, days, TestContext.Current.CancellationToken);

        news.Asked.ShouldBe(asked);
        reading.Announcements.Count.ShouldBe(50);
        reading.Announcements[0].ShouldBe(new VenueAnnouncementLine("deribit", "Maintenance", "Maintenance", new DateTimeOffset(2026, 12, 24, 8, 0, 0, TimeSpan.Zero)));
        reading.UnavailableVenues.ShouldBe(["bybit"]);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "{}")]
    [InlineData(HttpStatusCode.OK, "null")]
    [InlineData(HttpStatusCode.OK, "<html>")]
    public async Task News_that_cannot_be_read_are_said_unavailable(HttpStatusCode status, string body)
    {
        var news = new NewsAnswering(status, body);

        (await Should.ThrowAsync<ReadingUnavailableException>(() => Over(news).DescribeEconomicCalendarAsync(7, TestContext.Current.CancellationToken)))
            .Message.ShouldBe("The market news service does not answer.");
    }
}
