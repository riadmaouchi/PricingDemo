using System.Net;
using System.Text;
using Microsoft.Extensions.Options;
using PricingParameters.Adapters.MarketSources;

namespace PricingParameters.Api.Tests;

public sealed class FredObservationsTests
{
    private sealed class AnsweringSource(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public List<Uri> Asked { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Asked.Add(request.RequestUri!);
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }

        public HttpClient Client() => new(this) { BaseAddress = new Uri("https://source.example/") };
    }

    private const string Published = """{"observations":[{"date":"2026-12-25","value":"."},{"date":"2026-12-23","value":"15.68"},{"date":"2026-12-22","value":"17.35"}]}""";

    private static FredObservations ReadFrom(AnsweringSource source, string? key = "a key") => new(source.Client(), Options.Create(new FredOptions { ApiKey = key }));

    private static ImpliedOrRealizedVolatilitySource VolatilitiesFrom(AnsweringSource venues, FredObservations observations) =>
        new(new DeribitVolatilityIndexSource(venues.Client()), new BinanceRealizedVolatilitySource(venues.Client()), observations);

    [Fact]
    public async Task The_volatility_of_the_s_and_p_500_is_the_last_vix_published_skipping_holidays()
    {
        var fred = new AnsweringSource(HttpStatusCode.OK, Published);
        var venues = new AnsweringSource(HttpStatusCode.OK, "[]");

        (await VolatilitiesFrom(venues, ReadFrom(fred)).FindCurrentImpliedVolatilityAsync("SPX", TestContext.Current.CancellationToken)).ShouldNotBeNull().ShouldBe(0.1568, 1e-12);

        fred.Asked.ShouldHaveSingleItem().PathAndQuery.ShouldBe("/fred/series/observations?series_id=VIXCLS&file_type=json&sort_order=desc&limit=10&api_key=a%20key");
        venues.Asked.ShouldBeEmpty();
    }

    [Fact]
    public async Task Without_a_key_the_index_has_no_volatility_and_the_token_of_the_same_symbol_is_never_read()
    {
        var fred = new AnsweringSource(HttpStatusCode.OK, Published);
        var venues = new AnsweringSource(HttpStatusCode.OK, "[]");

        (await VolatilitiesFrom(venues, ReadFrom(fred, " ")).FindCurrentImpliedVolatilityAsync("SPX", TestContext.Current.CancellationToken)).ShouldBeNull();

        fred.Asked.ShouldBeEmpty();
        venues.Asked.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("BTC", "/public/get_index_price?index_name=btcdvol_usdc")]
    [InlineData("SOL", "/api/v3/klines?symbol=SOLUSDT&interval=1d&limit=31")]
    public async Task Crypto_volatility_still_comes_from_the_crypto_venues(string underlying, string asked)
    {
        var fred = new AnsweringSource(HttpStatusCode.OK, Published);
        var venues = new AnsweringSource(HttpStatusCode.ServiceUnavailable, "");

        (await VolatilitiesFrom(venues, ReadFrom(fred)).FindCurrentImpliedVolatilityAsync(underlying, TestContext.Current.CancellationToken)).ShouldBeNull();

        venues.Asked.ShouldHaveSingleItem().PathAndQuery.ShouldBe(asked);
        fred.Asked.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, """{"observations":[{"value":"."},{"value":null}]}""")]
    [InlineData(HttpStatusCode.OK, "{}")]
    [InlineData(HttpStatusCode.BadRequest, "{}")]
    public async Task An_outage_or_a_series_without_values_is_missing_market_data(HttpStatusCode status, string body) =>
        (await ReadFrom(new AnsweringSource(status, body)).FindLatestPercentageAsync("DGS3MO", TestContext.Current.CancellationToken)).ShouldBeNull();

    [Fact]
    public async Task The_risk_free_rate_comes_from_the_api_with_a_key_and_from_the_public_page_without_one()
    {
        var fred = new AnsweringSource(HttpStatusCode.OK, """{"observations":[{"value":"4.45"}]}""");
        var publicPage = new AnsweringSource(HttpStatusCode.OK, "observation_date,DGS3MO\n2026-12-22,4.31\n");

        (await new FredTreasuryBillRateSource(publicPage.Client(), ReadFrom(fred), TestClock.Current).FindCurrentRiskFreeRateAsync(TestContext.Current.CancellationToken)).ShouldNotBeNull().ShouldBe(0.0445, 1e-12);
        publicPage.Asked.ShouldBeEmpty();
        fred.Asked.ShouldHaveSingleItem().Query.ShouldContain("series_id=DGS3MO");

        (await new FredTreasuryBillRateSource(publicPage.Client(), ReadFrom(fred, null), TestClock.Current).FindCurrentRiskFreeRateAsync(TestContext.Current.CancellationToken)).ShouldNotBeNull().ShouldBe(0.0431, 1e-12);
        fred.Asked.Count.ShouldBe(1);
    }
}
