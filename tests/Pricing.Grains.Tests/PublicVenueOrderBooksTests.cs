using System.Collections.Concurrent;
using System.Net;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Quoting.Adapters.OrderBooks;
using Quoting.Entities;

namespace Pricing.Grains.Tests;

public sealed class PublicVenueOrderBooksTests
{
    private const string KrakenAnswer = """{"error":[],"result":{"XXBTZUSD":{"asks":[["50010.5","1.25",1]],"bids":[["50000.1","2e-3",1]]}}}""";
    private const string CoinbaseAnswer = """{"bids":[["50001","3","4"]],"asks":[["50011","5","6"]],"sequence":1}""";
    private const string BitstampAnswer = """{"timestamp":"1","bids":[["50002","7"]],"asks":[["50012","8"],["50013","9"]]}""";

    private const string OkxAnswer = """{"code":"0","msg":"","data":[{"asks":[["50020.8","0.2338","0","3"]],"bids":[["50019.7","0.3","0","3"]],"ts":"1798488835757"}]}""";
    private const string BinanceAnswer = """{"lastUpdateId":1,"bids":[["50018.63000000","14.38297000"]],"asks":[["50019.64000000","0.5"]]}""";
    private const string BybitAnswer = """{"retCode":0,"retMsg":"OK","result":{"s":"BTCUSDT","a":[["50017.1","0.52"]],"b":[["50016","1.05"]],"ts":1798488837775}}""";

    private sealed class VenuesForTests(Func<Uri, CancellationToken, Task<string>> answer) : HttpMessageHandler, IHttpClientFactory
    {
        public ConcurrentBag<string> Asked { get; } = [];

        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Asked.Add(request.RequestUri!.AbsoluteUri);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(await answer(request.RequestUri, cancellationToken), Encoding.UTF8, "application/json") };
        }
    }

    private static string AnswerOf(Uri address) => address.Host switch
    {
        "api.kraken.com" => KrakenAnswer,
        "api.exchange.coinbase.com" => CoinbaseAnswer,
        "www.okx.com" => OkxAnswer,
        "api.binance.com" => BinanceAnswer,
        "api.bybit.com" => BybitAnswer,
        _ => BitstampAnswer,
    };

    private static PublicVenueOrderBooks BooksFrom(VenuesForTests venues, HedgeOrderBooksOptions? options = null, TimeProvider? clock = null) =>
        new(venues, Options.Create(options ?? new HedgeOrderBooksOptions { Enabled = true }), clock ?? new FakeTimeProvider(), NullLogger<PublicVenueOrderBooks>.Instance);

    [Fact]
    public async Task The_books_of_every_venue_are_read_with_their_taker_fee()
    {
        var venues = new VenuesForTests((address, _) => Task.FromResult(AnswerOf(address)));

        var books = await BooksFrom(venues).ReadAsync(" btc ");

        books.Select(book => (book.Venue, book.TakerFee)).ShouldBe(
            [("Kraken", 0.008m), ("Coinbase", 0.006m), ("Bitstamp", 0.004m), ("OKX", 0.001m), ("Binance", 0.001m), ("Bybit", 0.001m)]);
        books.Select(book => book.QuoteCurrency).ShouldBe(["USD", "USD", "USD", "USDT", "USDT", "USDT"]);
        books[0].Bids.ShouldBe([new BookLevel(50_000.1m, 0.002m)]);
        books[0].Asks.ShouldBe([new BookLevel(50_010.5m, 1.25m)]);
        books[1].Asks.ShouldBe([new BookLevel(50_011m, 5m)]);
        books[2].Asks.ShouldBe([new BookLevel(50_012m, 8m), new BookLevel(50_013m, 9m)]);
        books[3].Bids.ShouldBe([new BookLevel(50_019.7m, 0.3m)]);
        books[3].Asks.ShouldBe([new BookLevel(50_020.8m, 0.2338m)]);
        books[4].Bids.ShouldBe([new BookLevel(50_018.63m, 14.38297m)]);
        books[4].Asks.ShouldBe([new BookLevel(50_019.64m, 0.5m)]);
        books[5].Bids.ShouldBe([new BookLevel(50_016m, 1.05m)]);
        books[5].Asks.ShouldBe([new BookLevel(50_017.1m, 0.52m)]);
        venues.Asked.ShouldBe(
            [
                "https://api.kraken.com/0/public/Depth?pair=XBTUSD&count=500",
                "https://api.exchange.coinbase.com/products/BTC-USD/book?level=2",
                "https://www.bitstamp.net/api/v2/order_book/btcusd/",
                "https://www.okx.com/api/v5/market/books?instId=BTC-USDT&sz=400",
                "https://api.binance.com/api/v3/depth?symbol=BTCUSDT&limit=1000",
                "https://api.bybit.com/v5/market/orderbook?category=spot&symbol=BTCUSDT&limit=1000",
            ],
            ignoreOrder: true);
    }

    [Theory]
    [InlineData("""{"error":["EQuery:Unknown asset pair"]}""")]
    [InlineData("""{"result":{}}""")]
    [InlineData("""{"result":{"X":{"bids":[["a lot","1"]],"asks":[]}}}""")]
    [InlineData("""{"result":{"X":{"bids":[["1"]],"asks":[]}}}""")]
    [InlineData("""{"result":{"X":{"bids":[["1e99","1"]],"asks":[]}}}""")]
    [InlineData("""{"result":{"X":{"bids":[[1,2]],"asks":[]}}}""")]
    [InlineData("not json")]
    public async Task An_unreadable_book_is_left_out_and_the_others_are_kept(string krakenAnswer)
    {
        var venues = new VenuesForTests((address, _) => address.Host switch
        {
            "api.kraken.com" => Task.FromResult(krakenAnswer),
            "www.bitstamp.net" => Task.FromResult(BitstampAnswer),
            "www.okx.com" => Task.FromResult("""{"code":"50013","msg":"Systems are busy. Please try again later."}"""),
            "api.bybit.com" => Task.FromResult("""{"retCode":10001,"retMsg":"Not supported symbols","result":{}}"""),
            _ => throw new HttpRequestException("unreachable"),
        });

        (await BooksFrom(venues).ReadAsync("ETH")).ShouldHaveSingleItem().Venue.ShouldBe("Bitstamp");
    }

    [Fact]
    public async Task A_venue_that_does_not_answer_in_time_is_left_out()
    {
        var clock = new FakeTimeProvider();
        var asked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var venues = new VenuesForTests(async (address, cancellationToken) =>
        {
            if (address.Host == "api.kraken.com")
            {
                asked.SetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            }

            return AnswerOf(address);
        });

        var reading = BooksFrom(venues, clock: clock).ReadAsync("BTC");
        await asked.Task;
        clock.Advance(TimeSpan.FromSeconds(2));

        (await reading).Select(book => book.Venue).ShouldBe(["Coinbase", "Bitstamp", "OKX", "Binance", "Bybit"]);
    }

    [Fact]
    public async Task No_venue_is_asked_while_the_books_are_off_or_for_a_symbol_that_is_not_one()
    {
        var venues = new VenuesForTests((address, _) => Task.FromResult(AnswerOf(address)));

        (await BooksFrom(venues, new HedgeOrderBooksOptions()).ReadAsync("BTC")).ShouldBeEmpty();
        (await BooksFrom(venues).ReadAsync("BTC/../ETH")).ShouldBeEmpty();
        (await BooksFrom(venues).ReadAsync(" ")).ShouldBeEmpty();
        venues.Asked.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Kraken", "0.0025", true)]
    [InlineData("kraken", "0", true)]
    [InlineData("Kraken", "0.1", false)]
    [InlineData("Kraken", "-0.001", false)]
    [InlineData("Krakn", "0.001", false)]
    public void A_taker_fee_of_the_configuration_replaces_the_default_of_a_known_venue(string venue, string fee, bool isValid)
    {
        var options = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [$"Quoting:HedgeOrderBooks:TakerFees:{venue}"] = fee })
            .Build()
            .GetSection(HedgeOrderBooksOptions.ConfigurationSectionName)
            .Get<HedgeOrderBooksOptions>()
            .ShouldNotBeNull();

        options.AreTakerFeesValid.ShouldBe(isValid);
        options.TakerFees[venue].ShouldBe(decimal.Parse(fee, System.Globalization.CultureInfo.InvariantCulture));
        options.TakerFees["Bitstamp"].ShouldBe(0.004m);
    }
}
