using System.Net;
using System.Text;
using System.Text.Json;
using MarketData.Adapters.Sources.OptionQuotes;
using MarketData.Entities;

namespace MarketData.Feeder.Tests;

public sealed class OptionTickerStreamTests
{
    private static readonly string[] Followed = ["BTC", "ETH"];
    private static readonly DateTimeOffset ReceivedAt = new(2026, 11, 27, 15, 0, 0, TimeSpan.Zero);

    private static IReadOnlyList<OptionQuoteUpdate> Read(IVenueOptionTickerSession session, string message) =>
        StreamingOptionQuoteSource.ReadQuotes(session, Encoding.UTF8.GetBytes(message), ReceivedAt);

    private static HttpClient VenueAnswering(Func<Uri, string?> answer) => new(new AnsweringHandler(answer));

    [Fact]
    public async Task Binance_streams_every_option_of_an_underlying_with_its_best_quotes_mark_and_volatility_in_dollars()
    {
        var stream = new BinanceOptionTickerStream();
        var session = (await stream.OpenSessionsAsync(VenueAnswering(_ => null), Followed, TestContext.Current.CancellationToken)).ShouldHaveSingleItem();

        var updates = Read(session, """
            {"stream":"btcusdt@optionMarkPrice","data":[
              {"s":"BTC-261225-92000-C","mp":"26.658","E":1795793552068,"e":"markPrice","i":"59928.13","bo":"30.000","ao":"35.000","bq":"6.00","aq":"27.67","vo":"0.622"},
              {"s":"BTC-261225-150000-C","mp":"0.5","E":1795793552068,"bo":"0.000","ao":"5.000","bq":"0.00","aq":"3.00","vo":"0.9"},
              {"s":"DOGE-261225-1-C","mp":"0.01","E":1795793552068,"bo":"0.01","ao":"0.02","bq":"1","aq":"1","vo":"1.1"},
              {"s":"BTC-NOT-AN-OPTION","mp":"1"}]}
            """);

        updates.Count.ShouldBe(2);
        var call = updates[0];
        (call.UnderlyingSymbol, call.ExpiryDate, call.Venue, call.QuotedAt).ShouldBe(("BTC", new DateOnly(2026, 12, 25), "binance", DateTimeOffset.FromUnixTimeMilliseconds(1795793552068)));
        call.Quote.ShouldBe(new ListedOptionQuote("BTC-261225-92000-C", 92_000m, QuotedOptionRight.Call, 30m, 35m, 26.658m, 0.622, 6m, 27.67m, DateTimeOffset.FromUnixTimeMilliseconds(1795793552068)));
        (updates[1].Quote.BidPrice, updates[1].Quote.BidAmount, updates[1].Quote.AskAmount).ShouldBe((null, null, 3m));
        session.Subscriptions.ShouldBeEmpty();
        stream.WebSocketAddressFor(Followed).ToString().ShouldBe("wss://fstream.binance.com/market/stream?streams=btcusdt@optionMarkPrice/ethusdt@optionMarkPrice");
        stream.KeepAliveMessage.ShouldBeNull();
        Read(session, """{"result":null,"id":1}""").ShouldBeEmpty();
    }

    [Fact]
    public async Task Bybit_subscribes_to_the_ticker_of_every_traded_option_listed_for_the_followed_underlyings()
    {
        var stream = new BybitOptionTickerStream();
        var askedFor = new List<string>();
        var symbols = Enumerable.Range(0, 60).Select(index => $"{{\"symbol\":\"BTC-29JAN27-{60_000 + (index * 1_000)}-C-USDT\",\"status\":\"Trading\"}}");
        var session = (await stream.OpenSessionsAsync(
            VenueAnswering(uri =>
            {
                askedFor.Add(uri.PathAndQuery);
                return uri.Query.Contains("baseCoin=BTC", StringComparison.Ordinal)
                    ? $$$"""{"result":{"list":[{{{string.Join(',', symbols)}}},{"symbol":"BTC-29JAN27-1000-C-USDT","status":"Delivering"}]}}"""
                    : null;
            }),
            Followed,
            TestContext.Current.CancellationToken)).ShouldHaveSingleItem();

        askedFor.ShouldBe(["/v5/market/instruments-info?category=option&baseCoin=BTC&limit=1000", "/v5/market/instruments-info?category=option&baseCoin=ETH&limit=1000"]);
        session.Subscriptions.Count.ShouldBe(2);
        var firstTopics = JsonElement.Parse(session.Subscriptions[0]).GetProperty("args");
        JsonElement.Parse(session.Subscriptions[0]).GetProperty("op").GetString().ShouldBe("subscribe");
        firstTopics.GetArrayLength().ShouldBe(BybitOptionTickerStream.TopicsPerSubscription);
        firstTopics[0].GetString().ShouldBe("tickers.BTC-29JAN27-60000-C-USDT");
        JsonElement.Parse(session.Subscriptions[1]).GetProperty("args").GetArrayLength().ShouldBe(10);
        stream.KeepAliveMessage.ShouldBe("""{"op":"ping"}""");
    }

    [Fact]
    public async Task Bybit_tickers_give_bid_ask_sizes_mark_and_mark_volatility_in_dollars()
    {
        var session = (await new BybitOptionTickerStream().OpenSessionsAsync(VenueAnswering(_ => null), Followed, TestContext.Current.CancellationToken)).ShouldHaveSingleItem();

        var update = Read(session, """
            {"topic":"tickers.BTC-29JAN27-70000-C-USDT","ts":1795793411241,"type":"snapshot","data":{"symbol":"BTC-29JAN27-70000-C-USDT","bidPrice":"1375","bidSize":"29.78","askPrice":"1390","askSize":"2.24","markPrice":"1385.70159682","markPriceIv":"0.4417","indexPrice":"59828.87"}}
            """).ShouldHaveSingleItem();

        (update.UnderlyingSymbol, update.ExpiryDate, update.Venue).ShouldBe(("BTC", new DateOnly(2027, 1, 29), "bybit"));
        update.Quote.ShouldBe(new ListedOptionQuote("BTC-29JAN27-70000-C-USDT", 70_000m, QuotedOptionRight.Call, 1_375m, 1_390m, 1_385.70159682m, 0.4417, 29.78m, 2.24m, DateTimeOffset.FromUnixTimeMilliseconds(1795793411241)));
        update.Forward.ShouldBeNull();
        Read(session, """{"topic":"tickers.BTC-29JAN27-70000-C-USDT","ts":1795793411241,"data":{"symbol":"BTC-29JAN27-70000-C-USDT","bidPrice":"1375","askPrice":"1390","underlyingPrice":"60120.4","indexPrice":"59828.87"}}""")
            .ShouldHaveSingleItem().Forward.ShouldBe(new VenueForward(60_120.4m, 59_828.87m, IsFuturesPrice: true));
        Read(session, """{"topic":"tickers.ETH-27NOV26-1700-P","ts":1795793411241,"data":{"symbol":"ETH-27NOV26-1700-P","bidPrice":"0","bidSize":"3","askPrice":"12","askSize":"5"}}""")
            .ShouldHaveSingleItem().Quote.ShouldBe(new ListedOptionQuote("ETH-27NOV26-1700-P", 1_700m, QuotedOptionRight.Put, null, 12m, null, null, null, 5m, DateTimeOffset.FromUnixTimeMilliseconds(1795793411241)));
        Read(session, """{"topic":"tickers.ETH-27NOV26-1800-C","ts":1795793411241,"data":{"symbol":"ETH-27NOV26-1800-C","bidPrice":"4","bidSize":"2","askPrice":"0","askSize":"7"}}""")
            .ShouldHaveSingleItem().Quote.AskAmount.ShouldBeNull();
        Read(session, """{"success":true,"data":{"failTopics":[],"successTopics":["tickers.BTC"]},"type":"COMMAND_RESP"}""").ShouldBeEmpty();
        Read(session, """{"topic":"tickers.SOL-29JAN27-100-C-USDT","data":{"symbol":"SOL-29JAN27-100-C-USDT","bidPrice":"1","askPrice":"2"}}""").ShouldBeEmpty();
    }

    [Fact]
    public async Task Okx_converts_coin_premiums_with_the_index_and_contracts_with_their_size_and_joins_the_mark_volatility()
    {
        var stream = new OkxOptionTickerStream();
        var session = (await stream.OpenSessionsAsync(
            VenueAnswering(uri => uri.Query.Contains("instFamily=BTC-USD", StringComparison.Ordinal)
                ? """{"data":[{"instId":"BTC-USD-261218-60000-C","ctVal":"1","ctMult":"0.01","state":"live"},{"instId":"BTC-USD-261218-1000-C","ctVal":"1","ctMult":"0.01","state":"expired"}]}"""
                : """{"data":[]}"""),
            Followed,
            TestContext.Current.CancellationToken)).ShouldHaveSingleItem();
        const string ticker = """{"arg":{"channel":"tickers","instId":"BTC-USD-261218-60000-C"},"data":[{"instId":"BTC-USD-261218-60000-C","bidPx":"0.0485","bidSz":"1427","askPx":"0.049","askSz":"2270","ts":"1795793456089"}]}""";

        Read(session, ticker).ShouldBeEmpty();
        Read(session, """{"arg":{"channel":"index-tickers","instId":"BTC-USD"},"data":[{"instId":"BTC-USD","idxPx":"60000","ts":"1795793456000"}]}""").ShouldBeEmpty();
        Read(session, """{"arg":{"channel":"opt-summary","instFamily":"BTC-USD"},"data":[{"instId":"BTC-USD-261218-60000-C","markVol":"0.5026"}]}""").ShouldBeEmpty();
        var update = Read(session, ticker).ShouldHaveSingleItem();
        update.Forward.ShouldBeNull();
        Read(session, """{"arg":{"channel":"opt-summary","instFamily":"BTC-USD"},"data":[{"instId":"BTC-USD-261218-60000-C","markVol":"0.5026","fwdPx":"60250.5"}]}""").ShouldBeEmpty();
        Read(session, ticker).ShouldHaveSingleItem().Forward.ShouldBe(new VenueForward(60_250.5m, 60_000m, IsFuturesPrice: true));

        (update.UnderlyingSymbol, update.ExpiryDate, update.Venue).ShouldBe(("BTC", new DateOnly(2026, 12, 18), "okx"));
        update.Quote.ShouldBe(new ListedOptionQuote("BTC-USD-261218-60000-C", 60_000m, QuotedOptionRight.Call, 2_910m, 2_940m, null, 0.5026, 14.27m, 22.70m, DateTimeOffset.FromUnixTimeMilliseconds(1795793456089)));
        var subscriptions = session.Subscriptions;
        subscriptions.Count.ShouldBe(2);
        var familyChannels = JsonElement.Parse(subscriptions[0]).GetProperty("args");
        (familyChannels[0].GetProperty("channel").GetString(), familyChannels[0].GetProperty("instId").GetString()).ShouldBe(("index-tickers", "BTC-USD"));
        (familyChannels[1].GetProperty("channel").GetString(), familyChannels[1].GetProperty("instFamily").GetString()).ShouldBe(("opt-summary", "BTC-USD"));
        var tickerChannel = JsonElement.Parse(subscriptions[1]).GetProperty("args").EnumerateArray().ShouldHaveSingleItem();
        (tickerChannel.GetProperty("channel").GetString(), tickerChannel.GetProperty("instId").GetString()).ShouldBe(("tickers", "BTC-USD-261218-60000-C"));
        subscriptions.ShouldAllBe(subscription => JsonElement.Parse(subscription, default).GetProperty("op").GetString() == "subscribe");
        Read(session, "pong").ShouldBeEmpty();
        Read(session, """{"event":"subscribe","arg":{"channel":"tickers","instId":"BTC-USD-261218-60000-C"}}""").ShouldBeEmpty();
        stream.KeepAliveMessage.ShouldBe("ping");
        stream.WebSocketAddressFor(Followed).ToString().ShouldBe("wss://ws.okx.com/ws/v5/public");
    }

    [Fact]
    public async Task Okx_spreads_its_tickers_over_connections_each_following_the_index_and_summary_of_its_families()
    {
        string ListingOf(string underlying) =>
            $$$"""{"data":[{{{string.Join(',', Enumerable.Range(1, 350).Select(index => $"{{\"instId\":\"{underlying}-USD-261218-{index * 10}-C\",\"ctVal\":\"1\",\"ctMult\":\"0.01\",\"state\":\"live\"}}"))}}}]}""";
        var sessions = await new OkxOptionTickerStream().OpenSessionsAsync(
            VenueAnswering(uri => uri.Query.Contains("instFamily=BTC-USD", StringComparison.Ordinal) ? ListingOf("BTC") : ListingOf("ETH")),
            Followed,
            TestContext.Current.CancellationToken);

        sessions.Count.ShouldBe(3);
        sessions.Sum(session => session.Subscriptions.Skip(1).Sum(subscription => JsonElement.Parse(subscription).GetProperty("args").GetArrayLength())).ShouldBe(700);
        string[] FamiliesOf(IVenueOptionTickerSession session) =>
            [.. JsonElement.Parse(session.Subscriptions[0]).GetProperty("args").EnumerateArray().Where(argument => argument.GetProperty("channel").GetString() == "index-tickers").Select(argument => argument.GetProperty("instId").GetString()!)];
        FamiliesOf(sessions[0]).ShouldBe(["BTC-USD"]);
        FamiliesOf(sessions[1]).ShouldBe(["BTC-USD", "ETH-USD"]);
        FamiliesOf(sessions[2]).ShouldBe(["ETH-USD"]);
    }

    [Fact]
    public async Task Okx_subscribes_tickers_in_bounded_batches()
    {
        var instruments = string.Join(',', Enumerable.Range(1, 250).Select(index => $"{{\"instId\":\"ETH-USD-261218-{index * 10}-P\",\"ctVal\":\"1\",\"ctMult\":\"0.1\",\"state\":\"live\"}}"));
        var session = (await new OkxOptionTickerStream().OpenSessionsAsync(
            VenueAnswering(uri => uri.Query.Contains("instFamily=ETH-USD", StringComparison.Ordinal) ? $$$"""{"data":[{{{instruments}}}]}""" : null),
            Followed,
            TestContext.Current.CancellationToken)).ShouldHaveSingleItem();

        session.Subscriptions.Select(subscription => JsonElement.Parse(subscription).GetProperty("args").GetArrayLength()).ShouldBe([2, 60, 60, 60, 60, 10]);
    }

    [Fact]
    public async Task A_venue_listing_without_instruments_subscribes_to_nothing()
    {
        var okx = await new OkxOptionTickerStream().OpenSessionsAsync(VenueAnswering(_ => """{"code":"50011","data":{}}"""), Followed, TestContext.Current.CancellationToken);
        var bybit = (await new BybitOptionTickerStream().OpenSessionsAsync(VenueAnswering(_ => """{"retCode":10006,"result":{}}"""), Followed, TestContext.Current.CancellationToken)).ShouldHaveSingleItem();

        okx.ShouldBeEmpty();
        bybit.Subscriptions.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("BTC-261225-85000-P", "BTC", "2026-12-25", 85_000, QuotedOptionRight.Put)]
    [InlineData("ETH-270326-1500.5-C", "ETH", "2027-03-26", 1_500.5, QuotedOptionRight.Call)]
    public void Binance_symbols_name_underlying_expiry_strike_and_right(string symbol, string underlying, string expiry, double strike, QuotedOptionRight right) =>
        BinanceOptionTickerStream.TermsOf(symbol).ShouldBe(new VenueOptionTerms(underlying, DateOnly.Parse(expiry, System.Globalization.CultureInfo.InvariantCulture), (decimal)strike, right));

    [Theory]
    [InlineData("BTC-261225-0-C")]
    [InlineData("BTC-261325-85000-C")]
    [InlineData("BTC-261225-85000-X")]
    [InlineData("BTC-261225-85000")]
    [InlineData("-261225-85000-C")]
    public void Malformed_symbols_are_not_options(string symbol)
    {
        BinanceOptionTickerStream.TermsOf(symbol).ShouldBeNull();
        BybitOptionTickerStream.TermsOf(symbol).ShouldBeNull();
        OkxOptionTickerStream.TermsOf(symbol).ShouldBeNull();
    }

    [Fact]
    public void Bybit_and_okx_symbols_name_their_terms()
    {
        BybitOptionTickerStream.TermsOf("BTC-5DEC26-58000-P").ShouldBe(new VenueOptionTerms("BTC", new DateOnly(2026, 12, 5), 58_000m, QuotedOptionRight.Put));
        BybitOptionTickerStream.TermsOf("ETH-29JAN27-2000-C-USDT").ShouldBe(new VenueOptionTerms("ETH", new DateOnly(2027, 1, 29), 2_000m, QuotedOptionRight.Call));
        OkxOptionTickerStream.TermsOf("ETH-USD-270326-2500-C").ShouldBe(new VenueOptionTerms("ETH", new DateOnly(2027, 3, 26), 2_500m, QuotedOptionRight.Call));
        OkxOptionTickerStream.TermsOf("ETH-USDT-270326-2500-C").ShouldBeNull();
    }

    private sealed class AnsweringHandler(Func<Uri, string?> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(answer(request.RequestUri!) is { } body
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") }
                : new HttpResponseMessage(HttpStatusCode.NotFound));
    }
}
