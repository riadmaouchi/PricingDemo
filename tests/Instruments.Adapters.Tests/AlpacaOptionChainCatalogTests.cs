using Instruments.Adapters.Catalogs;
using Instruments.Entities;
using Microsoft.Extensions.Options;
using OpenFeature;

namespace Instruments.Adapters.Tests;

public sealed class AlpacaOptionChainCatalogTests
{
    private static readonly DateTimeOffset ChristmasEve = new(2026, 12, 24, 22, 0, 0, TimeSpan.Zero);

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static string Contract(string expiry, string right, string strike, string tradable = "true") =>
        $$"""{"symbol":"SPXW-{{expiry}}-{{right}}-{{strike}}","tradable":{{tradable}},"expiration_date":"{{expiry}}","type":"{{right}}","strike_price":"{{strike}}","multiplier":"100"}""";

    [Fact]
    public async Task The_weekly_options_of_the_index_are_listed_page_after_page_on_the_strikes_followed()
    {
        var handler = new RecordedVenueResponses(uri => uri.Query switch
        {
            var query when query.Contains("page_token", StringComparison.Ordinal) => $$"""{"option_contracts":[{{Contract("2026-12-31", "put", "7400")}}],"next_page_token":null}""",
            var query when query.Contains("2026-12-31", StringComparison.Ordinal) => $$"""{"option_contracts":[{{Contract("2026-12-31", "call", "7400")}},{{Contract("2026-12-31", "call", "7405")}},{{Contract("2026-12-31", "call", "7425", "false")}}],"next_page_token":"a="}""",
            _ => $$"""{"option_contracts":[{{Contract("2027-01-08", "call", "7450")}}]}""",
        });
        var options = Options.Create(new AlpacaCatalogOptions { WeeklyExpiries = 2 });
        var catalog = new AlpacaOptionChainCatalog(new HttpClient(handler) { BaseAddress = options.Value.BaseAddress }, options, Api.Instance.GetClient(), new FixedTime(ChristmasEve));

        var chains = await catalog.ListAvailableChainsAsync(TestContext.Current.CancellationToken).ToListAsync(TestContext.Current.CancellationToken);

        chains.Select(chain => (chain.UnderlyingSymbol, chain.ExpiryDate)).ShouldBe([("SPX", new DateOnly(2026, 12, 31)), ("SPX", new DateOnly(2027, 1, 8))]);
        var ticks = new TickSizeSchedule(0.05m, [new TickSizeStep(3m, 0.10m)]);
        chains[0].VenueOptions.ShouldBe(
        [
            new ListedVenueOption(7_400m, OptionRight.Call, new VenueListing("alpaca", "SPXW-2026-12-31-call-7400", "USD", 100m, 1m, ticks)),
            new ListedVenueOption(7_400m, OptionRight.Put, new VenueListing("alpaca", "SPXW-2026-12-31-put-7400", "USD", 100m, 1m, ticks)),
        ]);
        handler.RequestedUris.Select(uri => uri.PathAndQuery).ShouldBe(
        [
            "/v2/options/contracts?underlying_symbols=SPX&root_symbol=SPXW&expiration_date=2026-12-31&limit=1000",
            "/v2/options/contracts?underlying_symbols=SPX&root_symbol=SPXW&expiration_date=2026-12-31&limit=1000&page_token=a%3D",
            "/v2/options/contracts?underlying_symbols=SPX&root_symbol=SPXW&expiration_date=2027-01-08&limit=1000",
        ]);
    }
}
