using System.Net;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Positions.Adapters.Settlement;
using Positions.UseCases;

namespace Positions.Adapters.Tests;

public sealed class IndexSettlementTests
{
    private static readonly DateOnly Expiry = new(2026, 12, 23);
    private const string CloseOfTheDay = """{"observations":[{"date":"2026-12-23","value":"7378.44"}]}""";

    private sealed class SourceForTests(Func<HttpResponseMessage> answer) : HttpMessageHandler
    {
        public List<Uri> Asked { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Asked.Add(request.RequestUri!);
            return Task.FromResult(answer());
        }
    }

    private static SourceForTests Answering(string body) =>
        new(() => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") });

    private static FredIndexClosingPrices ClosesFrom(SourceForTests source, string? apiKey = "a key") =>
        new(new HttpClient(source) { BaseAddress = FredIndexClosingPrices.BaseAddress }, Options.Create(new FredOptions { ApiKey = apiKey }));

    private static Task<decimal?> CloseOf(SourceForTests source, string underlyingSymbol = "SPX", string? apiKey = "a key") =>
        ClosesFrom(source, apiKey).FindAsync(underlyingSymbol, Expiry, TestContext.Current.CancellationToken);

    [Fact]
    public async Task An_index_option_settles_at_the_official_close_of_its_expiry_day()
    {
        var fred = Answering(CloseOfTheDay);

        (await CloseOf(fred)).ShouldBe(7_378.44m);

        fred.Asked.ShouldHaveSingleItem().PathAndQuery.ShouldBe(
            "/fred/series/observations?series_id=SP500&file_type=json&observation_start=2026-12-23&observation_end=2026-12-23&api_key=a%20key");
    }

    [Theory]
    [InlineData("""{"observations":[]}""")]
    [InlineData("""{"observations":[{"date":"2026-12-23","value":"."}]}""")]
    [InlineData("""{"observations":[{"date":"2026-12-22","value":"7318.07"}]}""")]
    [InlineData("""{"error_code":400}""")]
    [InlineData("not json")]
    public async Task A_close_not_published_yet_is_no_price_and_never_the_close_of_another_day(string answer) =>
        (await CloseOf(Answering(answer))).ShouldBeNull();

    [Fact]
    public async Task An_unreachable_source_is_no_price()
    {
        (await CloseOf(new SourceForTests(() => new HttpResponseMessage(HttpStatusCode.TooManyRequests)))).ShouldBeNull();
        (await CloseOf(new SourceForTests(() => throw new HttpRequestException("unreachable")))).ShouldBeNull();
    }

    [Theory]
    [InlineData("SPX", null)]
    [InlineData("SPX", " ")]
    [InlineData("NDX", "a key")]
    public async Task Nothing_is_asked_without_a_key_or_for_an_index_without_a_series(string underlyingSymbol, string? apiKey)
    {
        var fred = Answering(CloseOfTheDay);

        (await CloseOf(fred, underlyingSymbol, apiKey)).ShouldBeNull();

        fred.Asked.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_host_gives_the_configured_key_to_the_closes_of_the_index()
    {
        var fred = Answering(CloseOfTheDay);
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Configuration["ConnectionStrings:" + PositionsAdaptersHostBuilderExtensions.DatabaseConnectionName] = "Host=nowhere";
        builder.Configuration[FredOptions.SectionName + ":ApiKey"] = "configured";
        builder.AddPositionsAdapters(_ => null);
        builder.Services.ConfigureHttpClientDefaults(client => client.ConfigurePrimaryHttpMessageHandler(() => fred));
        using var host = builder.Build();

        (await host.Services.GetRequiredService<IDeliveryPrices>().FindAsync("SPX", Expiry, TestContext.Current.CancellationToken)).ShouldBe(7_378.44m);

        fred.Asked.ShouldHaveSingleItem().AbsoluteUri.ShouldStartWith("https://api.stlouisfed.org/");
        fred.Asked[0].Query.ShouldEndWith("api_key=configured");
    }

    [Fact]
    public async Task Each_product_settles_on_its_own_source_only()
    {
        var fred = Answering(CloseOfTheDay);
        var deribit = Answering("""{"result":{"data":[{"date":"2026-12-23","delivery_price":63512.25}]}}""");
        var prices = new DeliveryPricesByProduct(new DeribitDeliveryPrices(new HttpClient(deribit) { BaseAddress = DeribitDeliveryPrices.BaseAddress }), ClosesFrom(fred));

        (await prices.FindAsync("SPX", Expiry, TestContext.Current.CancellationToken)).ShouldBe(7_378.44m);
        deribit.Asked.ShouldBeEmpty();

        (await prices.FindAsync("BTC", Expiry, TestContext.Current.CancellationToken)).ShouldBe(63_512.25m);
        fred.Asked.Count.ShouldBe(1);
    }
}
