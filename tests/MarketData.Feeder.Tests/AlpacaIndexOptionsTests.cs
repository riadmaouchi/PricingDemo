using System.Globalization;
using System.Net;
using System.Text;
using MarketData.Adapters;
using MarketData.Adapters.Sources.Alpaca;
using MarketData.Entities;
using MarketData.UseCases;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace MarketData.Feeder.Tests;

public sealed class AlpacaIndexOptionsTests
{
    private static readonly DateTimeOffset InSession = new(2026, 12, 28, 15, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset OnChristmas = new(2026, 12, 25, 15, 0, 0, TimeSpan.Zero);
    private const string StampOfTheVenue = "2026-12-28T14:59:59.676964254Z";
    private static readonly DateTimeOffset QuotedAt = DateTimeOffset.Parse("2026-12-28T14:59:59.6769642Z", CultureInfo.InvariantCulture);

    private sealed class AnsweringVenue(Func<Uri, (HttpStatusCode Status, string Body)> answer) : HttpMessageHandler, IHttpClientFactory
    {
        public List<string> Asked { get; } = [];

        public HttpClient CreateClient(string name) => new(this, disposeHandler: false) { BaseAddress = new Uri("https://data.example/") };

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Asked.Add(request.RequestUri!.PathAndQuery);
            var (status, body) = answer(request.RequestUri);
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }

    private static string Snapshot(string contract, decimal bid, decimal ask) =>
        string.Create(CultureInfo.InvariantCulture, $$$"""
            "{{{contract}}}":{"latestQuote":{"ap":{{{ask}}},"as":7,"bp":{{{bid}}},"bs":3,"t":"{{{StampOfTheVenue}}}"}}
            """);

    private static string PageOf(string? nextPage, params string[] snapshots) =>
        $$$"""{"next_page_token":"{{{nextPage}}}","snapshots":{ {{{string.Join(',', snapshots)}}} }}""";

    private static string ChainAt(decimal level, string expiry = "261229") => PageOf(null, [.. new[] { 7_390m, 7_400m, 7_410m }.SelectMany(strike =>
    {
        var call = Math.Max(level - strike, 0) + 10;
        var put = call - level + strike;
        return new[] { Snapshot($"SPXW{expiry}C0{strike:0}000", call - 1, call + 1), Snapshot($"SPXW{expiry}P0{strike:0}000", put - 1, put + 1) };
    })]);

    private static AlpacaOptionQuoteSnapshot SnapshotOf(int weeklyExpiries) => new(Options.Create(new AlpacaOptions { WeeklyExpiries = weeklyExpiries }));

    [Fact]
    public async Task Every_page_of_an_expiry_is_read_with_the_times_of_the_venue_and_empty_sides_left_out()
    {
        var venue = new AnsweringVenue(uri => (HttpStatusCode.OK, uri.Query.Contains("page_token", StringComparison.Ordinal)
            ? PageOf(null, Snapshot("SPXW261231P07425000", 0, 33.95m), Snapshot("SPX261231P07405000", 1, 2), Snapshot("SPXW261231X07405000", 1, 2))
            : PageOf("next=", Snapshot("SPXW261231C07305000", 1, 2), Snapshot("SPXW261231C07300000", 33.65m, 33.95m), "\"SPXW261231C07350000\":{}")));

        var quotes = await SnapshotOf(1).ReadAsync(venue.CreateClient("alpaca"), ["SPX"], InSession, TestContext.Current.CancellationToken);

        quotes.Select(quote => quote.Quote).ShouldBe(
        [
            new ListedOptionQuote("SPXW261231C07300000", 7_300m, QuotedOptionRight.Call, 33.65m, 33.95m, null, null, 3, 7, QuotedAt),
            new ListedOptionQuote("SPXW261231P07425000", 7_425m, QuotedOptionRight.Put, null, 33.95m, null, null, null, 7, QuotedAt),
        ]);
        quotes.ShouldAllBe(quote => quote.UnderlyingSymbol == "SPX" && quote.Venue == "alpaca" && quote.ExpiryDate == new DateOnly(2026, 12, 31) && quote.QuotedAt == QuotedAt);
        venue.Asked.ShouldBe(
        [
            "/v1beta1/options/snapshots/SPXW?feed=indicative&limit=1000&expiration_date=2026-12-31",
            "/v1beta1/options/snapshots/SPXW?feed=indicative&limit=1000&expiration_date=2026-12-31&page_token=next%3D",
        ]);
    }

    [Fact]
    public async Task The_strikes_of_the_next_expiries_are_read_around_the_level_the_first_one_implies()
    {
        var venue = new AnsweringVenue(_ => (HttpStatusCode.OK, ChainAt(7_400)));

        await SnapshotOf(2).ReadAsync(venue.CreateClient("alpaca"), ["SPX"], InSession, TestContext.Current.CancellationToken);

        venue.Asked.Count.ShouldBe(2);
        venue.Asked[1].ShouldEndWith("&expiration_date=2027-01-08&strike_price_gte=6290&strike_price_lte=8510");
    }

    [Fact]
    public async Task Nothing_is_asked_while_the_exchange_is_closed_nor_for_an_underlying_alpaca_does_not_trade()
    {
        var venue = new AnsweringVenue(_ => (HttpStatusCode.OK, ChainAt(7_400)));

        (await SnapshotOf(2).ReadAsync(venue.CreateClient("alpaca"), ["SPX"], OnChristmas, TestContext.Current.CancellationToken)).ShouldBeEmpty();
        (await SnapshotOf(2).ReadAsync(venue.CreateClient("alpaca"), ["BTC"], InSession, TestContext.Current.CancellationToken)).ShouldBeEmpty();

        venue.Asked.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_refused_request_is_an_outage_never_an_empty_market()
    {
        var venue = new AnsweringVenue(_ => (HttpStatusCode.TooManyRequests, "{}"));

        await Should.ThrowAsync<HttpRequestException>(() => SnapshotOf(1).ReadAsync(venue.CreateClient("alpaca"), ["SPX"], InSession, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task The_index_is_the_level_its_options_imply_at_the_time_of_the_venue_and_survives_an_outage()
    {
        var polls = 0;
        var venue = new AnsweringVenue(_ => ++polls == 2 ? (HttpStatusCode.TooManyRequests, "{}") : (HttpStatusCode.OK, ChainAt(7_400 + polls)));
        var clock = new FakeTimeProvider(InSession);
        await using var services = new ServiceCollection().AddMetrics().BuildServiceProvider();
        var source = new AlpacaIndexPriceSource(
            venue, new VenueSwitches(), Options.Create(new AlpacaOptions()), new Relayed(["SPX"]), clock,
            ActivatorUtilities.CreateInstance<MarketDataMetrics>(services), NullLogger<AlpacaIndexPriceSource>.Instance);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        await using var quotes = source.StreamQuotesAsync(timeout.Token).GetAsyncEnumerator(timeout.Token);

        (await NextAsync(quotes, venue, clock, timeout.Token)).ShouldBe(new UnderlyingPriceQuote("SPX", 7_401, QuotedAt, "alpaca"));
        (await NextAsync(quotes, venue, clock, timeout.Token)).Price.ShouldBe(7_403);

        venue.Asked[0].ShouldEndWith("&expiration_date=2026-12-29");
        venue.Asked.Skip(1).Take(2).ShouldAllBe(asked => asked.EndsWith("&strike_price_gte=7326.99&strike_price_lte=7475.01", StringComparison.Ordinal));
    }

    [Fact]
    public void Crypto_venues_never_follow_an_index_whose_symbol_is_also_a_token()
    {
        var relayed = new Relayed(["BTC", "SPX"]);
        var crypto = UnderlyingsTradedOnVenue.Crypto(relayed);
        var alpaca = UnderlyingsTradedOnVenue.Alpaca(relayed);

        crypto.CurrentSpotUnderlyings().ShouldBe(["BTC"]);
        crypto.CurrentOptionUnderlyings().ShouldBe(["BTC"]);
        alpaca.CurrentSpotUnderlyings().ShouldBe(["SPX"]);
        alpaca.CurrentOptionUnderlyings().ShouldBe(["SPX"]);
        (crypto.RelaysChain("SPX", default), crypto.RelaysChain("BTC", default)).ShouldBe((false, true));
        crypto.Version.ShouldBe(relayed.Version);
        crypto.ChangedAfter(3).ShouldBeSameAs(relayed.ChangedAfter(3));
    }

    private static async Task<UnderlyingPriceQuote> NextAsync(IAsyncEnumerator<UnderlyingPriceQuote> quotes, AnsweringVenue venue, FakeTimeProvider clock, CancellationToken cancellationToken)
    {
        var next = quotes.MoveNextAsync().AsTask();
        while (!next.IsCompleted)
        {
            var alreadyAsked = venue.Asked.Count;
            clock.Advance(new AlpacaOptions().IndexPollingInterval);
            while (!next.IsCompleted && venue.Asked.Count == alreadyAsked)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await Task.Yield();
            }
        }

        (await next).ShouldBeTrue();
        return quotes.Current;
    }

    private sealed class Relayed(IReadOnlyList<string> symbols) : IRelayedUnderlyings
    {
        private readonly Task changed = new TaskCompletionSource().Task;

        public long Version => 7;

        public IReadOnlyList<string> CurrentOptionUnderlyings() => symbols;

        public IReadOnlyList<string> CurrentSpotUnderlyings() => symbols;

        public bool RelaysChain(string underlyingSymbol, DateOnly expiryDate) => true;

        public Task ChangedAfter(long version) => changed;
    }
}
