using System.Net;
using System.Text;
using MarketData.Adapters.Sources.Venues;

namespace MarketData.Feeder.Tests;

public sealed class KrakenSpotPriceReaderTests
{
    private sealed class KrakenTicker(string answer) : HttpMessageHandler
    {
        public List<Uri> Asked { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Asked.Add(request.RequestUri!);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(answer, Encoding.UTF8, "application/json") });
        }
    }

    private static async Task<(double? Price, Uri Asked)> ReadAsync(string underlyingSymbol, string answer)
    {
        var reader = new KrakenSpotPriceReader();
        var ticker = new KrakenTicker(answer);
        using var httpClient = new HttpClient(ticker);
        httpClient.BaseAddress = reader.BaseAddress;
        var price = await reader.ReadLastPriceAsync(httpClient, underlyingSymbol, TestContext.Current.CancellationToken);
        return (price, ticker.Asked.ShouldHaveSingleItem());
    }

    [Fact]
    public async Task The_last_trade_of_the_pair_is_the_price_and_bitcoin_is_asked_under_its_kraken_name()
    {
        var (price, asked) = await ReadAsync("BTC", """{"error":[],"result":{"XXBTZUSD":{"a":["60010.0","1","1.0"],"c":["60005.5","0.01"]}}}""");

        price.ShouldBe(60_005.5);
        asked.Query.ShouldBe("?pair=XBTUSD");
    }

    [Fact]
    public async Task An_answer_without_result_or_without_pair_has_no_price()
    {
        (await ReadAsync("ETH", """{"error":["EQuery:Unknown asset pair"]}""")).Price.ShouldBeNull();
        (await ReadAsync("ETH", """{"error":[],"result":{}}""")).Price.ShouldBeNull();
    }

    [Fact]
    public async Task Dogecoin_is_asked_under_its_kraken_name()
    {
        (await ReadAsync("DOGE", """{"error":[],"result":{"XDGUSD":{"c":["0.41","100"]}}}""")).Asked.Query.ShouldBe("?pair=XDGUSD");
    }
}
