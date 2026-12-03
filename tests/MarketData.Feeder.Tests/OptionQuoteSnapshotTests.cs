using System.Collections.Frozen;
using System.Net;
using System.Text;
using System.Text.Json;
using MarketData.Adapters.Sources.OptionQuotes;
using MarketData.Entities;

namespace MarketData.Feeder.Tests;

public sealed class OptionQuoteSnapshotTests
{
    private static readonly string[] Followed = ["BTC", "ETH"];
    private static readonly DateTimeOffset ReadAt = new(2026, 11, 27, 18, 0, 0, TimeSpan.Zero);

    private static HttpClient VenueAnswering(Func<Uri, string?> answer) => new(new AnsweringHandler(answer));

    [Fact]
    public async Task Binance_joins_the_mark_and_its_volatility_to_the_best_quotes_of_every_followed_option()
    {
        var asked = new List<string>();
        var quotes = await new BinanceOptionQuoteSnapshot().ReadAsync(
            VenueAnswering(uri =>
            {
                asked.Add(uri.AbsolutePath);
                return uri.AbsolutePath.EndsWith("/ticker", StringComparison.Ordinal)
                    ? """[{"symbol":"BTC-261225-85000-C","bidPrice":"50","askPrice":"55"},{"symbol":"BTC-261225-90000-C","bidPrice":"0","askPrice":"30"},{"symbol":"DOGE-261225-1-C","bidPrice":"1","askPrice":"2"}]"""
                    : """[{"symbol":"BTC-261225-85000-C","markPrice":"48.629","markIV":"0.571"}]""";
            }),
            Followed,
            ReadAt,
            TestContext.Current.CancellationToken);

        asked.ShouldBe(["/eapi/v1/ticker", "/eapi/v1/mark"]);
        quotes.Count.ShouldBe(2);
        (quotes[0].Venue, quotes[0].ExpiryDate, quotes[0].QuotedAt).ShouldBe(("binance", new DateOnly(2026, 12, 25), ReadAt));
        quotes[0].Quote.ShouldBe(new ListedOptionQuote("BTC-261225-85000-C", 85_000m, QuotedOptionRight.Call, 50m, 55m, 48.629m, 0.571, null, null, ReadAt));
        (quotes[1].Quote.BidPrice, quotes[1].Quote.AskPrice, quotes[1].Quote.MarkPrice).ShouldBe((null, 30m, null));
    }

    [Fact]
    public async Task Binance_without_its_tickers_quotes_nothing_and_without_its_marks_quotes_bid_and_ask_only()
    {
        (await new BinanceOptionQuoteSnapshot().ReadAsync(VenueAnswering(_ => null), Followed, ReadAt, TestContext.Current.CancellationToken)).ShouldBeEmpty();
        var withoutMarks = await new BinanceOptionQuoteSnapshot().ReadAsync(
            VenueAnswering(uri => uri.AbsolutePath.EndsWith("/ticker", StringComparison.Ordinal) ? """[{"symbol":"ETH-261225-2000-P","bidPrice":"10","askPrice":"12"}]""" : """{"code":-1}"""),
            Followed,
            ReadAt,
            TestContext.Current.CancellationToken);

        withoutMarks.ShouldHaveSingleItem().Quote.MarkImpliedVolatility.ShouldBeNull();
    }

    [Fact]
    public async Task Bybit_reads_the_tickers_of_each_followed_underlying_with_sizes_mark_and_venue_time()
    {
        var asked = new List<string>();
        var quotes = await new BybitOptionQuoteSnapshot().ReadAsync(
            VenueAnswering(uri =>
            {
                asked.Add(uri.Query);
                return uri.Query.Contains("baseCoin=BTC", StringComparison.Ordinal)
                    ? """{"retCode":0,"time":1795801203412,"result":{"list":[{"symbol":"BTC-29JAN27-70000-C-USDT","bid1Price":"1375","bid1Size":"24.33","ask1Price":"1390","ask1Size":"5.13","markPrice":"1383.37","markIv":"0.4417"}]}}"""
                    : """{"retCode":10001,"result":{}}""";
            }),
            Followed,
            ReadAt,
            TestContext.Current.CancellationToken);

        asked.ShouldBe(["?category=option&baseCoin=BTC", "?category=option&baseCoin=ETH"]);
        var quote = quotes.ShouldHaveSingleItem();
        quote.Quote.ShouldBe(new ListedOptionQuote("BTC-29JAN27-70000-C-USDT", 70_000m, QuotedOptionRight.Call, 1_375m, 1_390m, 1_383.37m, 0.4417, 24.33m, 5.13m, DateTimeOffset.FromUnixTimeMilliseconds(1795801203412)));
        BybitOptionQuoteSnapshot.QuotesOf(JsonElement.Parse("""{"result":{"list":[{"symbol":"BTC-29JAN27-70000-C-USDT","bid1Price":"1"}]}}"""), new HashSet<string>(["BTC"]), ReadAt)
            .ShouldHaveSingleItem().QuotedAt.ShouldBe(ReadAt);
    }

    [Fact]
    public async Task Okx_converts_the_family_tickers_with_its_index_and_contract_sizes_and_joins_the_mark_volatility()
    {
        var quotes = await new OkxOptionQuoteSnapshot().ReadAsync(
            VenueAnswering(uri => (uri.AbsolutePath, uri.Query.Contains("BTC-USD", StringComparison.Ordinal)) switch
            {
                (_, false) => """{"data":[]}""",
                ("/api/v5/public/instruments", _) => """{"data":[{"instId":"BTC-USD-261218-60000-C","ctVal":"1","ctMult":"0.01","state":"live"}]}""",
                ("/api/v5/market/index-tickers", _) => """{"data":[{"instId":"BTC-USD","idxPx":"60000"}]}""",
                ("/api/v5/public/opt-summary", _) => """{"data":[{"instId":"BTC-USD-261218-60000-C","markVol":"0.5026"}]}""",
                ("/api/v5/market/tickers", _) => """{"data":[{"instId":"BTC-USD-261218-60000-C","bidPx":"0.0485","bidSz":"1427","askPx":"0.049","askSz":"2270","ts":"1795793456089"},{"instId":"ETH-USD-261218-2000-C","bidPx":"0.1","askPx":"0.2","ts":"1795793456089"}]}""",
                _ => null,
            }),
            Followed,
            ReadAt,
            TestContext.Current.CancellationToken);

        quotes.ShouldHaveSingleItem().Quote.ShouldBe(new ListedOptionQuote("BTC-USD-261218-60000-C", 60_000m, QuotedOptionRight.Call, 2_910m, 2_940m, null, 0.5026, 14.27m, 22.70m, DateTimeOffset.FromUnixTimeMilliseconds(1795793456089)));
    }

    [Fact]
    public void Okx_quotes_nothing_without_an_index_and_falls_back_to_one_coin_per_contract_and_to_the_read_time()
    {
        var sizes = FrozenDictionary<string, decimal>.Empty;
        var tickers = JsonElement.Parse("""{"data":[{"instId":"BTC-USD-261218-60000-C","bidPx":"0.05","bidSz":"2","askPx":"0.06","askSz":"3"}]}""");

        OkxOptionQuoteSnapshot.QuotesOf("BTC", sizes, JsonElement.Parse("""{"data":[]}"""), null, tickers, ReadAt).ShouldBeEmpty();
        var quote = OkxOptionQuoteSnapshot.QuotesOf("BTC", sizes, JsonElement.Parse("""{"data":[{"idxPx":"60000"}]}"""), null, tickers, ReadAt).ShouldHaveSingleItem();
        (quote.Quote.BidAmount, quote.Quote.AskAmount, quote.QuotedAt, quote.Quote.MarkImpliedVolatility).ShouldBe((2m, 3m, ReadAt, null));
    }

    [Fact]
    public void An_error_answer_instead_of_the_tickers_quotes_nothing()
    {
        BinanceOptionQuoteSnapshot.QuotesOf(JsonElement.Parse("""{"code":-1121,"msg":"Invalid symbol."}"""), null, new HashSet<string>(["BTC"]), ReadAt).ShouldBeEmpty();
    }

    [Fact]
    public void An_okx_summary_without_its_instrument_is_ignored()
    {
        var tickers = JsonElement.Parse("""{"data":[{"instId":"BTC-USD-261218-60000-C","bidPx":"0.05","askPx":"0.06"}]}""");
        var summaries = JsonElement.Parse("""{"data":[{"markVol":"0.6"},{"instId":"BTC-USD-261218-60000-C","markVol":"0.5"}]}""");

        OkxOptionQuoteSnapshot.QuotesOf("BTC", new Dictionary<string, decimal>(), JsonElement.Parse("""{"data":[{"idxPx":"60000"}]}"""), summaries, tickers, ReadAt)
            .ShouldHaveSingleItem().Quote.MarkImpliedVolatility.ShouldBe(0.5);
    }

    [Fact]
    public void Missing_or_malformed_lists_give_no_items()
    {
        VenueOptionQuoteSnapshots.ItemsOf(JsonElement.Parse("""{"result":{"list":{}}}"""), "result", "list").ShouldBeEmpty();
        VenueOptionQuoteSnapshots.ItemsOf(JsonElement.Parse("""{"result":[]}"""), "result", "list").ShouldBeEmpty();
        VenueOptionQuoteSnapshots.ItemsOf(JsonElement.Parse("""[]"""), "data").ShouldBeEmpty();
        VenueOptionQuoteSnapshots.ItemsOf(JsonElement.Parse("""{"data":[1,2]}"""), "data").Count().ShouldBe(2);
    }

    private sealed class AnsweringHandler(Func<Uri, string?> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(answer(request.RequestUri!) is { } body
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") }
                : new HttpResponseMessage(HttpStatusCode.NotFound));
    }
}
