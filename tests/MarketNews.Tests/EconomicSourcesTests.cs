using System.Net;
using MarketNews.Adapters.EconomicSources;
using MarketNews.Entities;

namespace MarketNews.Tests;

public sealed class EconomicSourcesTests
{
    private sealed class Answering(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public List<string> Asked { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Asked.Add(request.RequestUri!.PathAndQuery);
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(answer(request));
        }
    }

    private static HttpClient Site(Uri address, Answering answering) => new(answering) { BaseAddress = address };

    private static HttpResponseMessage Page(string content) => new(HttpStatusCode.OK) { Content = new StringContent(content) };

    private static string Recorded(string file) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Recorded", file));

    private static DateTimeOffset Utc(int year, int month, int day, int hour, int minute) => new(year, month, day, hour, minute, 0, TimeSpan.Zero);

    private static IReadOnlyList<DateTimeOffset> Decisions(string page, int year) =>
        [.. FederalReserveMeetings.EventsIn(page).Where(planned => planned.Kind == EconomicEventKind.CentralBankDecision && planned.ScheduledAt.Year == year).Select(planned => planned.ScheduledAt)];

    [Fact]
    public void The_decisions_of_the_federal_reserve_fall_on_the_last_day_of_each_meeting_at_two_in_washington()
    {
        Decisions(Recorded("federal-reserve-meetings.html"), 2027).ShouldBe(
        [
            Utc(2027, 1, 27, 19, 0),
            Utc(2027, 3, 17, 18, 0),
            Utc(2027, 4, 28, 18, 0),
            Utc(2027, 6, 9, 18, 0),
            Utc(2027, 7, 28, 18, 0),
            Utc(2027, 9, 15, 18, 0),
            Utc(2027, 11, 17, 19, 0),
        ]);
    }

    [Fact]
    public void A_meeting_about_strategy_only_is_not_a_decision()
    {
        var page = Recorded("federal-reserve-meetings.html");

        page.ShouldContain("Monetary Policy Strategy Meeting");
        FederalReserveMeetings.EventsIn(page).ShouldNotContain(planned => planned.ScheduledAt.Year == 2027 && planned.ScheduledAt.Month == 10);
    }

    [Fact]
    public void A_meeting_across_two_months_ends_in_the_second_one()
    {
        var page = Recorded("federal-reserve-meetings.html");

        Decisions(page, 2024).ShouldContain(Utc(2024, 5, 1, 18, 0));
        Decisions(page, 2024).Count.ShouldBe(8);
    }

    [Fact]
    public void Each_decision_is_followed_by_its_press_conference_half_an_hour_later()
    {
        var events = FederalReserveMeetings.EventsIn(Recorded("federal-reserve-meetings.html"));

        events.Where(planned => planned.Kind == EconomicEventKind.CentralBankPressConference).Select(planned => planned.ScheduledAt.AddMinutes(-30))
            .ShouldBe(events.Where(planned => planned.Kind == EconomicEventKind.CentralBankDecision).Select(planned => planned.ScheduledAt));
        events.ShouldAllBe(planned => planned.Source == FederalReserveMeetings.SourceName);
    }

    [Theory]
    [InlineData("August", "22 (notation vote)")]
    [InlineData("February", "28-30")]
    [InlineData("Smarch", "1-2")]
    [InlineData("March", "")]
    public void What_is_not_a_scheduled_meeting_is_left_out(string month, string days) =>
        FederalReserveMeetings.EventsIn($"""
            <div class="panel"><div class="panel-heading">2027 FOMC Meetings</div>
            <div class="fomc-meeting"><div class="fomc-meeting__month">{month}</div><div class="fomc-meeting__date">{days}</div></div></div>
            <div class="panel"><div class="panel-heading">Other meetings</div>
            <div class="fomc-meeting"><div class="fomc-meeting__month">March</div><div class="fomc-meeting__date">1-2</div></div></div>
            """).ShouldBeEmpty();

    [Fact]
    public void The_gross_domestic_product_and_consumer_spending_are_read_at_their_published_instant()
    {
        var events = EconomicAnalysisReleases.EventsIn(Recorded("economic-analysis-releases.json"));

        foreach (var kind in new[] { EconomicEventKind.GrossDomesticProduct, EconomicEventKind.ConsumerSpending })
        {
            events.Where(planned => planned.Kind == kind && planned.ScheduledAt.Year == 2027).Select(planned => planned.ScheduledAt).Take(3)
                .ShouldBe([Utc(2027, 1, 28, 13, 30), Utc(2027, 2, 25, 13, 30), Utc(2027, 3, 31, 12, 30)]);
        }

        events.Distinct().Count().ShouldBe(events.Count);
        events.Select(planned => planned.Kind).Distinct().Count().ShouldBe(2);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("""{"Gross Domestic Product":"moved"}""")]
    [InlineData("""{"Gross Domestic Product":{"release_dates":"soon"}}""")]
    [InlineData("""{"Gross Domestic Product":{"release_dates":["soon",3]}}""")]
    public void A_schedule_of_another_shape_gives_no_event(string json) => EconomicAnalysisReleases.EventsIn(json).ShouldBeEmpty();

    [Fact]
    public async Task Inflation_and_employment_are_released_at_half_past_eight_in_washington_on_the_days_fred_gives()
    {
        var fred = new Answering(request => Page(request.RequestUri!.Query.Contains("release_id=10", StringComparison.Ordinal)
            ? """{"release_dates":[{"release_id":10,"date":"2027-07-14"},{"release_id":10,"date":"2027-01-13"}]}"""
            : """{"release_dates":[{"release_id":50,"date":"2027-01-08"}]}"""));

        var events = await new LaborStatisticsReleases(Site(LaborStatisticsReleases.BaseAddress, fred), "a key").AnnouncedEventsAsync(TestContext.Current.CancellationToken);

        events!.Select(planned => (planned.Kind, planned.ScheduledAt)).ShouldBe(
        [
            (EconomicEventKind.Inflation, Utc(2027, 7, 14, 12, 30)),
            (EconomicEventKind.Inflation, Utc(2027, 1, 13, 13, 30)),
            (EconomicEventKind.Employment, Utc(2027, 1, 8, 13, 30)),
        ]);
        fred.Asked.ShouldAllBe(asked => asked.StartsWith("/fred/release/dates?", StringComparison.Ordinal)
            && asked.Contains("include_release_dates_with_no_data=true", StringComparison.Ordinal)
            && asked.EndsWith("api_key=a%20key", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    public async Task Without_a_key_fred_is_never_asked(string? key)
    {
        var fred = new Answering(_ => Page("{}"));

        (await new LaborStatisticsReleases(Site(LaborStatisticsReleases.BaseAddress, fred), key).AnnouncedEventsAsync(TestContext.Current.CancellationToken)).ShouldBeNull();

        fred.Asked.ShouldBeEmpty();
    }

    [Fact]
    public async Task One_release_missing_from_fred_makes_the_whole_source_unavailable()
    {
        var fred = new Answering(request => Page(request.RequestUri!.Query.Contains("release_id=10", StringComparison.Ordinal)
            ? """{"release_dates":[{"date":"2027-01-13"}]}"""
            : "{}"));

        (await new LaborStatisticsReleases(Site(LaborStatisticsReleases.BaseAddress, fred), "key").AnnouncedEventsAsync(TestContext.Current.CancellationToken)).ShouldBeNull();
    }

    [Fact]
    public async Task A_site_that_refuses_or_answers_something_else_is_unavailable_and_a_cancelled_reading_stays_cancelled()
    {
        var token = TestContext.Current.CancellationToken;
        var refusing = new Answering(_ => new HttpResponseMessage(HttpStatusCode.Forbidden));
        var notJson = new Answering(_ => Page("<html>"));

        (await new FederalReserveMeetings(Site(FederalReserveMeetings.BaseAddress, refusing)).AnnouncedEventsAsync(token)).ShouldBeNull();
        (await new EconomicAnalysisReleases(Site(EconomicAnalysisReleases.BaseAddress, refusing)).AnnouncedEventsAsync(token)).ShouldBeNull();
        (await new EconomicAnalysisReleases(Site(EconomicAnalysisReleases.BaseAddress, notJson)).AnnouncedEventsAsync(token)).ShouldBeNull();
        refusing.Asked.ShouldBe(["/monetarypolicy/fomccalendars.htm", "/API/signup/release_dates.json"]);
        await Should.ThrowAsync<OperationCanceledException>(() =>
            new FederalReserveMeetings(Site(FederalReserveMeetings.BaseAddress, refusing)).AnnouncedEventsAsync(new CancellationToken(canceled: true)));
    }
}
