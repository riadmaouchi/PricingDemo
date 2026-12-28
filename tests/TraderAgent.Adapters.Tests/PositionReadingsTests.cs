using System.Net;
using System.Text;
using NSubstitute;
using TraderAgent.Adapters.Readings;

namespace TraderAgent.Adapters.Tests;

public sealed class PositionReadingsTests
{
    private const string Midnight = "2027-01-12T23:00:00Z";
    private const string Now = "2027-01-13T13:10:00Z";

    private sealed class PositionsAnswering(HttpStatusCode status, string body) : HttpMessageHandler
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

    private static PositionReadings Over(PositionsAnswering positions)
    {
        var clients = Substitute.For<IHttpClientFactory>();
        clients.CreateClient(PositionReadings.Service).Returns(_ => new HttpClient(positions) { BaseAddress = new Uri("http://positions-api") });
        var trader = Substitute.For<ISignedInTrader>();
        trader.AccessToken.Returns("token-of-ada");
        return new PositionReadings(clients, trader);
    }

    private static string Position(int netQuantity) =>
        $$"""{"optionId":"0199a000-0000-7000-8000-000000000007","underlyingSymbol":"BTC","expiryDate":"2027-01-29","strike":48000,"right":"Call","netQuantity":{{netQuantity}},"averageOpenPrice":2010.5,"realizedProfitAndLoss":-120,"tradeCount":3,"lastTradedAt":"2027-01-12T10:00:00Z"}""";

    [Fact]
    public async Task Open_positions_of_an_underlying_are_read_with_the_token_of_the_trader_largest_first()
    {
        var positions = new PositionsAnswering(HttpStatusCode.OK, $"[{Position(2)},{Position(0)},{Position(-25)},{Position(7)}]");

        var reading = await Over(positions).DescribePositionsAsync(" btc ", TestContext.Current.CancellationToken);

        positions.Asked.ShouldBe("/v1/positions?underlyingSymbol=BTC");
        positions.Authorization.ShouldBe("Bearer token-of-ada");
        reading.UnderlyingSymbol.ShouldBe("BTC");
        reading.OpenPositions.ShouldBe(3);
        reading.Largest.Select(position => position.NetQuantity).ShouldBe([-25m, 7m, 2m]);
        reading.Largest[0].ShouldBe(new PositionLine(new DateOnly(2027, 1, 29), 48_000m, "Call", -25m, 2_010.5m, -120m, new DateTimeOffset(2027, 1, 12, 10, 0, 0, TimeSpan.Zero)));
    }

    [Fact]
    public async Task At_most_50_positions_are_told_and_the_others_are_counted()
    {
        var positions = new PositionsAnswering(HttpStatusCode.OK, $"[{string.Join(',', Enumerable.Range(1, 60).Select(Position))}]");

        var reading = await Over(positions).DescribePositionsAsync("BTC", TestContext.Current.CancellationToken);

        reading.Largest.Count.ShouldBe(50);
        reading.OpenPositions.ShouldBe(60);
    }

    [Fact]
    public async Task The_result_of_a_period_keeps_what_could_not_be_measured()
    {
        var positions = new PositionsAnswering(HttpStatusCode.OK, """[{"underlyingSymbol":"BTC","result":-31500.25,"optionsMeasured":11,"optionsNotMeasured":1},{"underlyingSymbol":"ETH","result":null,"optionsMeasured":0,"optionsNotMeasured":4}]""");

        var results = await Over(positions).DescribeDeskResultAsync(Midnight, Now, TestContext.Current.CancellationToken);

        positions.Asked.ShouldBe("/v1/positions/result?from=2027-01-12T23%3A00%3A00Z&to=2027-01-13T13%3A10%3A00Z");
        results.ShouldBe([new UnderlyingResultLine("BTC", -31_500.25m, 11, 1), new UnderlyingResultLine("ETH", null, 0, 4)]);
    }

    [Theory]
    [InlineData(Now, Midnight, "The period must end after its start, at most 31 days later.")]
    [InlineData(Now, Now, "The period must end after its start, at most 31 days later.")]
    [InlineData("2026-12-13T13:09:59Z", Now, "The period must end after its start, at most 31 days later.")]
    [InlineData("yesterday", Now, "The instants must be formatted as yyyy-MM-ddTHH:mm:ssZ.")]
    public async Task A_period_the_service_would_refuse_is_never_asked(string from, string to, string why)
    {
        var positions = new PositionsAnswering(HttpStatusCode.OK, "[]");

        (await Should.ThrowAsync<ReadingUnavailableException>(() => Over(positions).DescribeDeskResultAsync(from, to, TestContext.Current.CancellationToken))).Message.ShouldBe(why);

        positions.Asked.ShouldBeNull();
    }

    [Fact]
    public async Task A_period_of_31_days_is_asked() =>
        (await Over(new PositionsAnswering(HttpStatusCode.OK, "[]")).DescribeDeskResultAsync("2026-12-13T13:10:00Z", Now, TestContext.Current.CancellationToken)).ShouldBeEmpty();

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, "{}")]
    [InlineData(HttpStatusCode.OK, "null")]
    public async Task Positions_that_cannot_be_read_are_said_unavailable(HttpStatusCode status, string body)
    {
        var positions = Over(new PositionsAnswering(status, body));

        (await Should.ThrowAsync<ReadingUnavailableException>(() => positions.DescribePositionsAsync("BTC", TestContext.Current.CancellationToken))).Message.ShouldBe("The positions service does not answer.");
        (await Should.ThrowAsync<ReadingUnavailableException>(() => positions.DescribeDeskResultAsync(Midnight, Now, TestContext.Current.CancellationToken))).Message.ShouldBe("The positions service does not answer.");
    }
}
