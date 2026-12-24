using System.Net;
using System.Text;
using System.Text.Json;
using Gateway.DeskModelContext;
using ModelContextProtocol;

namespace Gateway.Tests.DeskModelContext;

public sealed class HedgeBacktestToolsTests
{
    private const string OneHedge = """
        {"underlyingSymbol":"BTC","marketSamples":600,"arrivalPrice":100000,"periodTimeWeightedPrice":100050,"periodVolumeWeightedPrice":100075,"periodTradedVolume":40,
         "hedges":[{"strategy":"Pov","participationRate":0.1,"followsVolumeProfile":false,"refusal":null,"state":"Expired","filled":4,"averagePrice":100060,
                    "slippageAgainstArrival":6,"slippageAgainstTimeWeightedPrice":1,"slippageAgainstVolumeWeightedPrice":-1.5,
                    "remaining":[{"at":"2026-12-21T09:00:00+00:00","units":10},{"at":"2026-12-21T09:10:00+00:00","units":6}]}]}
        """;

    private sealed class BacktesterAnswering(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public string? Path { get; private set; }

        public JsonElement Asked { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Path = request.RequestUri!.AbsolutePath;
            Asked = JsonElement.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
            return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }

    private static Task<HedgeBacktestReading> AskAsync(BacktesterAnswering answering, string startsAt = "2026-12-21T09:00:00Z") =>
        new HedgeBacktestTools(new HedgeBacktester(new HttpClient(answering) { BaseAddress = new Uri("http://quoting-backtester") }))
            .BacktestHedgeAsync("BTC", "Buy", 10m, "Pov", startsAt, "2026-12-21T09:10:00Z", 30, 101_000m, 0.1m, TestContext.Current.CancellationToken);

    [Fact]
    public async Task A_hedge_is_replayed_by_the_backtester_and_read_with_the_prices_of_its_period()
    {
        using var answering = new BacktesterAnswering(HttpStatusCode.OK, OneHedge);

        var reading = await AskAsync(answering);

        answering.Path.ShouldBe("/v1/hedge-comparisons");
        answering.Asked.GetRawText().ShouldBe("""{"underlyingSymbol":"BTC","side":"Buy","units":10,"startsAt":"2026-12-21T09:00:00+00:00","endsAt":"2026-12-21T09:10:00+00:00","settings":[{"strategy":"Pov","participationRate":0.1}],"sliceSeconds":30,"limitPrice":101000}""");
        (reading with { Remaining = [] }).ShouldBeEquivalentTo(new HedgeBacktestReading(null, "Expired", 600, 4m, 100_060m, 100_000m, 100_050m, 100_075m, 40m, 6m, 1m, -1.5m, false, []));
        reading.Remaining.Select(point => point.Units).ShouldBe([10m, 6m]);
    }

    [Fact]
    public async Task A_period_that_was_not_recorded_is_named()
    {
        using var answering = new BacktesterAnswering(HttpStatusCode.OK, """{"marketSamples":0,"periodTradedVolume":0,"hedges":[]}""");

        var reading = await AskAsync(answering);

        (reading.Refusal, reading.State, reading.Filled).ShouldBe((HedgeBacktestTools.MarketNotRecorded, null, 0m));
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, """{"errors":{"side":["side is Buy or Sell."],"units":["units is above zero."]}}""", "side is Buy or Sell. units is above zero.")]
    [InlineData(HttpStatusCode.ServiceUnavailable, "{}", "The market history does not answer.")]
    [InlineData(HttpStatusCode.Forbidden, "{}", "The backtester answered 403.")]
    [InlineData(HttpStatusCode.OK, "null", "The backtester answered nothing.")]
    public async Task What_the_backtester_refuses_is_said_to_the_assistant(HttpStatusCode status, string body, string reason)
    {
        using var answering = new BacktesterAnswering(status, body);

        (await Should.ThrowAsync<McpException>(() => AskAsync(answering))).Message.ShouldBe(reason);
    }

    [Fact]
    public async Task An_instant_that_cannot_be_read_is_refused_before_any_call()
    {
        using var answering = new BacktesterAnswering(HttpStatusCode.OK, OneHedge);

        (await Should.ThrowAsync<McpException>(() => AskAsync(answering, startsAt: "yesterday"))).Message.ShouldBe("startsAt must be an ISO 8601 instant.");
        answering.Path.ShouldBeNull();
    }
}
