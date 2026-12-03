using System.Net;
using System.Text;
using BenchmarkDotNet.Attributes;
using MarketData.Adapters.Sources.OptionQuotes;

namespace Pricing.Benchmarks;

[MemoryDiagnoser]
public class VenueOptionTickerParsingBenchmarks
{
    private const int BinanceOptionsPerMessage = 50;
    private static readonly DateTimeOffset ReceivedAt = new(2026, 11, 28, 9, 0, 0, TimeSpan.Zero);
    private static readonly string[] Followed = ["BTC"];
    private static readonly HashSet<string> FollowedOnDeribit = ["BTC"];

    private static readonly byte[] BinanceMessage = Encoding.UTF8.GetBytes(
        $$$"""{"stream":"btcusdt@optionMarkPrice","data":[{{{string.Join(',', Enumerable.Range(0, BinanceOptionsPerMessage).Select(index =>
            $$"""{"s":"BTC-261225-{{60_000 + (index * 1_000)}}-C","mp":"26.658","E":1795793552068,"e":"markPrice","i":"59928.13","bo":"30.000","ao":"35.000","bq":"6.00","aq":"27.67","vo":"0.622"}"""))}}}]}""");

    private static readonly byte[] BybitMessage = Encoding.UTF8.GetBytes(
        """{"topic":"tickers.BTC-29JAN27-70000-C-USDT","ts":1795793411241,"type":"snapshot","data":{"symbol":"BTC-29JAN27-70000-C-USDT","bidPrice":"1375","bidSize":"29.78","askPrice":"1390","askSize":"2.24","markPrice":"1385.70159682","markPriceIv":"0.4417","indexPrice":"59828.87"}}""");

    private static readonly byte[] OkxMessage = Encoding.UTF8.GetBytes(
        """{"arg":{"channel":"tickers","instId":"BTC-USD-261218-60000-C"},"data":[{"instId":"BTC-USD-261218-60000-C","bidPx":"0.0485","bidSz":"1427","askPx":"0.049","askSz":"2270","ts":"1795793456089"}]}""");

    private static readonly byte[] DeribitMessage = Encoding.UTF8.GetBytes(
        """{"jsonrpc":"2.0","method":"subscription","params":{"channel":"ticker.BTC-25DEC26-60000-C.100ms","data":{"timestamp":1795714355817,"instrument_name":"BTC-25DEC26-60000-C","best_bid_price":0.059,"best_ask_price":0.06,"mark_price":0.0596,"mark_iv":48.85,"index_price":60000.0,"best_bid_amount":32.3,"best_ask_amount":23.1,"greeks":{"delta":0.5575}}}}""");

    private IVenueOptionTickerSession binance = null!;
    private IVenueOptionTickerSession bybit = null!;
    private IVenueOptionTickerSession okx = null!;

    [GlobalSetup]
    public async Task OpenOneSessionPerVenue()
    {
        binance = (await new BinanceOptionTickerStream().OpenSessionsAsync(VenueAnswering(_ => null), Followed, CancellationToken.None))[0];
        bybit = (await new BybitOptionTickerStream().OpenSessionsAsync(VenueAnswering(_ => null), Followed, CancellationToken.None))[0];
        okx = (await new OkxOptionTickerStream().OpenSessionsAsync(
            VenueAnswering(uri => uri.Query.Contains("instFamily=BTC-USD", StringComparison.Ordinal)
                ? """{"data":[{"instId":"BTC-USD-261218-60000-C","ctVal":"1","ctMult":"0.01","state":"live"}]}"""
                : """{"data":[]}"""),
            Followed,
            CancellationToken.None))[0];
        StreamingOptionQuoteSource.ReadQuotes(okx, """{"arg":{"channel":"index-tickers","instId":"BTC-USD"},"data":[{"instId":"BTC-USD","idxPx":"60000","ts":"1795793456000"}]}"""u8.ToArray(), ReceivedAt);
        StreamingOptionQuoteSource.ReadQuotes(okx, """{"arg":{"channel":"opt-summary","instFamily":"BTC-USD"},"data":[{"instId":"BTC-USD-261218-60000-C","markVol":"0.5026"}]}"""u8.ToArray(), ReceivedAt);
    }

    [Benchmark(Description = "Binance: one option of an optionMarkPrice message", OperationsPerInvoke = BinanceOptionsPerMessage)]
    public int BinanceOption() => StreamingOptionQuoteSource.ReadQuotes(binance, BinanceMessage, ReceivedAt).Count;

    [Benchmark(Description = "Bybit: one tickers message")]
    public int BybitTicker() => StreamingOptionQuoteSource.ReadQuotes(bybit, BybitMessage, ReceivedAt).Count;

    [Benchmark(Description = "OKX: one tickers message")]
    public int OkxTicker() => StreamingOptionQuoteSource.ReadQuotes(okx, OkxMessage, ReceivedAt).Count;

    [Benchmark(Description = "Deribit: one ticker notification")]
    public object? DeribitTicker() => DeribitOptionTickerSource.ReadNotification(DeribitMessage, FollowedOnDeribit);

    private static HttpClient VenueAnswering(Func<Uri, string?> answer) => new(new AnsweringHandler(answer));

    private sealed class AnsweringHandler(Func<Uri, string?> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(answer(request.RequestUri!) is { } body
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") }
                : new HttpResponseMessage(HttpStatusCode.NotFound));
    }
}
