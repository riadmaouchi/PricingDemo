using System.Globalization;
using System.Net;
using System.Text;
using System.Web;
using PricingParameters.Adapters.MarketSources;
using PricingParameters.UseCases;

namespace PricingParameters.Api.Tests;

public sealed class DeribitDailyMarketSourceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 27, 19, 30, 0, TimeSpan.Zero);
    private static readonly DateOnly Yesterday = new(2026, 12, 26);

    private sealed class ChristmasWeekend : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class Deribit(Func<Uri, string?> answer) : HttpMessageHandler
    {
        public List<Uri> Asked { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Asked.Add(request.RequestUri!);
            return Task.FromResult(answer(request.RequestUri!) is { } body
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") }
                : new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        }
    }

    private static bool AsksPrices(Uri asked) => asked.AbsolutePath.EndsWith("get_tradingview_chart_data", StringComparison.Ordinal);

    private static (long From, long To) PeriodOf(Uri asked)
    {
        var query = HttpUtility.ParseQueryString(asked.Query);
        return (long.Parse(query["start_timestamp"]!, CultureInfo.InvariantCulture), long.Parse(query["end_timestamp"]!, CultureInfo.InvariantCulture));
    }

    private static string EveryHourAndEveryDay(Uri asked)
    {
        var (from, to) = PeriodOf(asked);
        if (!AsksPrices(asked))
        {
            var candles = Enumerable.Range(0, (int)((to - from) / 86_400_000) + 1).Select(day => $"[{from + (day * 86_400_000L)},1,2,3,{50 + (day % 10)}]");
            return $$$"""{"result":{"data":[{{{string.Join(',', candles)}}}],"continuation":null}}""";
        }

        long[] hours = [.. Enumerable.Range(0, (int)((to - from) / 3_600_000) + 1).Select(hour => from + (hour * 3_600_000L))];
        var closes = hours.Select(hour => DateTimeOffset.FromUnixTimeMilliseconds(hour).Hour + 1_000);
        return $$$"""{"result":{"ticks":[{{{string.Join(',', hours)}}}],"close":[{{{string.Join(',', closes)}}}]}}""";
    }

    private static Task<IReadOnlyList<DailyMarket>> ReadAsync(Deribit deribit, string underlying = "BTC") =>
        new DeribitDailyMarketSource(new HttpClient(deribit) { BaseAddress = new Uri("https://source.example/api/v2/") }, new ChristmasWeekend())
            .ListFinishedDaysAsync(underlying, TestContext.Current.CancellationToken);

    [Fact]
    public async Task Each_finished_day_has_the_price_and_the_volatility_of_the_same_midnight()
    {
        var deribit = new Deribit(EveryHourAndEveryDay);

        var days = await ReadAsync(deribit);

        days.Count.ShouldBe(1_000);
        (days[0].Day, days[^1].Day).ShouldBe((Yesterday.AddDays(-999), Yesterday));
        days.ShouldAllBe(day => day.Price == 1_023);
        (days[0].ImpliedVolatility, days[^1].ImpliedVolatility).ShouldBe((0.50, 0.59));
    }

    [Fact]
    public async Task The_history_is_asked_in_periods_short_enough_to_be_answered_whole_and_that_never_overlap()
    {
        var deribit = new Deribit(EveryHourAndEveryDay);

        await ReadAsync(deribit, "ETH");

        var periods = deribit.Asked.Where(AsksPrices).Select(PeriodOf).ToArray();
        periods.Length.ShouldBe(5);
        periods.ShouldAllBe(period => ((period.To - period.From) / 3_600_000) + 1 == 4_800);
        periods.Zip(periods.Skip(1)).ShouldAllBe(pair => pair.Second.From - pair.First.To == 3_600_000);
        deribit.Asked.ShouldAllBe(asked => asked.Query.Contains("=ETH", StringComparison.Ordinal));
        deribit.Asked.Count.ShouldBe(6);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_outage_gives_no_history_rather_than_a_shorter_one(bool ofThePrices)
    {
        var deribit = new Deribit(asked => AsksPrices(asked) == ofThePrices && PeriodOf(asked).To > Now.AddDays(-300).ToUnixTimeMilliseconds() ? null : EveryHourAndEveryDay(asked));

        (await ReadAsync(deribit)).ShouldBeEmpty();
    }

    [Fact]
    public async Task An_answer_without_a_result_gives_no_history() =>
        (await ReadAsync(new Deribit(_ => """{"error":{"code":-32602}}"""))).ShouldBeEmpty();

    [Fact]
    public async Task A_day_without_a_volatility_is_left_out()
    {
        var deribit = new Deribit(asked => AsksPrices(asked) ? EveryHourAndEveryDay(asked) : """{"result":{"data":[[1798156800000,1,2,3,59.12]]}}""");

        (await ReadAsync(deribit)).ShouldHaveSingleItem().ShouldBe(new DailyMarket(new DateOnly(2026, 12, 25), 1_023, 0.5912));
    }

    [Fact]
    public async Task An_underlying_without_a_volatility_index_is_never_asked()
    {
        var deribit = new Deribit(EveryHourAndEveryDay);

        (await ReadAsync(deribit, "SOL")).ShouldBeEmpty();

        deribit.Asked.ShouldBeEmpty();
    }
}
