using Instruments.Adapters.Catalogs;
using Instruments.Entities;
using Microsoft.Extensions.Options;
using OpenFeature;

namespace Instruments.Adapters.Tests;

public sealed class VenueCatalogParsingTests
{
    private static readonly IFeatureClient FlagsWithDefaults = Api.Instance.GetClient();
    private static readonly IOptions<OptionCatalogUnderlyings> BitcoinOnly = Options.Create(new OptionCatalogUnderlyings { Symbols = ["BTC"] });

    private const string DeribitBitcoinOptions = """
        {"result":[{"instrument_name":"BTC-26NOV26-52000-C","base_currency":"BTC","quote_currency":"BTC","option_type":"call","strike":52000.0,
          "expiration_timestamp":1795680000000,"tick_size":0.0001,"tick_size_steps":[{"tick_size":0.0005,"above_price":0.005}],
          "contract_size":1.0,"min_trade_amount":0.1}]}
        """;

    private const string OkxBitcoinOptions = """
        {"code":"0","data":[{"instId":"BTC-USD-261126-50000-C","stk":"50000","optType":"C","expTime":"1795680000000","tickSz":"0.0001",
          "ctMult":"0.01","minSz":"1","settleCcy":"BTC","state":"live"},
          {"instId":"BTC-USD-261126-50000-P","stk":"50000","optType":"P","expTime":"1795680000000","tickSz":"0.0001",
          "ctMult":"0.01","minSz":"1","settleCcy":"BTC","state":"suspend"}]}
        """;

    private const string BybitBitcoinOptions = """
        {"retCode":0,"result":{"nextPageCursor":"","list":[{"symbol":"BTC-24SEP27-10000-P-USDT","optionsType":"Put","deliveryTime":"1821772800000",
          "status":"Trading","quoteCoin":"USDT","priceFilter":{"minPrice":"5","tickSize":"5"},"lotSizeFilter":{"minOrderQty":"0.01"}}]}}
        """;

    private const string BinanceOptions = """
        {"optionSymbols":[{"symbol":"BTC-261225-85000-C","side":"CALL","underlying":"BTCUSDT","quoteAsset":"USDT","strikePrice":"85000.000",
          "expiryDate":1798185600000,"unit":1,"minQty":"0.01",
          "filters":[{"filterType":"PRICE_FILTER","minPrice":"15.000","tickSize":"5.000"},{"filterType":"LOT_SIZE","minQty":"0.01"}]},
          {"symbol":"XAU-261225-3000-C","side":"CALL","underlying":"XAUUSDT","quoteAsset":"USDT","strikePrice":"3000","expiryDate":1798185600000,
          "unit":1,"minQty":"0.01","filters":[{"filterType":"PRICE_FILTER","tickSize":"0.1"}]}]}
        """;

    private static HttpClient ClientAnswering(string payload, Uri baseAddress) =>
        new(new RecordedVenueResponses(_ => payload)) { BaseAddress = baseAddress };

    private static async Task<IReadOnlyList<UseCases.ListOptionChainCommand>> ChainsOf(UseCases.IOptionChainCatalog catalog) =>
        await catalog.ListAvailableChainsAsync(TestContext.Current.CancellationToken).ToListAsync(TestContext.Current.CancellationToken);

    [Fact]
    public async Task Deribit_listing_keeps_its_stepped_tick_sizes_and_coin_premium()
    {
        var handler = new RecordedVenueResponses(uri => uri.Query.Contains("currency=BTC", StringComparison.Ordinal) ? DeribitBitcoinOptions : """{"result":[]}""");
        var catalog = new DeribitOptionChainCatalog(new HttpClient(handler) { BaseAddress = DeribitOptionChainCatalog.BaseAddress }, BitcoinOnly, FlagsWithDefaults);

        var chain = (await ChainsOf(catalog)).ShouldHaveSingleItem();

        chain.ExpiryDate.ShouldBe(new DateOnly(2026, 11, 26));
        var option = chain.VenueOptions.ShouldNotBeNull().ShouldHaveSingleItem();
        option.Right.ShouldBe(OptionRight.Call);
        option.Strike.ShouldBe(52_000m);
        option.Listing.ShouldBe(new VenueListing("deribit", "BTC-26NOV26-52000-C", "BTC", 1m, 0.1m, new TickSizeSchedule(0.0001m, [new TickSizeStep(0.005m, 0.0005m)])));
        handler.RequestedUris.Select(uri => uri.Query).ShouldContain(query => query.Contains("currency=USDC", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Okx_listing_keeps_its_contract_multiplier_and_skips_suspended_contracts()
    {
        var catalog = new OkxOptionChainCatalog(ClientAnswering(OkxBitcoinOptions, OkxOptionChainCatalog.BaseAddress), BitcoinOnly, FlagsWithDefaults);

        var option = (await ChainsOf(catalog)).ShouldHaveSingleItem().VenueOptions.ShouldNotBeNull().ShouldHaveSingleItem();

        option.Listing.ShouldBe(new VenueListing("okx", "BTC-USD-261126-50000-C", "BTC", 0.01m, 1m, TickSizeSchedule.Uniform(0.0001m)));
    }

    [Fact]
    public async Task Bybit_listing_reads_the_strike_from_the_symbol_and_the_tick_from_the_price_filter()
    {
        var catalog = new BybitOptionChainCatalog(ClientAnswering(BybitBitcoinOptions, BybitOptionChainCatalog.BaseAddress), BitcoinOnly, FlagsWithDefaults);

        var option = (await ChainsOf(catalog)).ShouldHaveSingleItem().VenueOptions.ShouldNotBeNull().ShouldHaveSingleItem();

        option.Strike.ShouldBe(10_000m);
        option.Right.ShouldBe(OptionRight.Put);
        option.Listing.ShouldBe(new VenueListing("bybit", "BTC-24SEP27-10000-P-USDT", "USDT", 1m, 0.01m, TickSizeSchedule.Uniform(5m)));
    }

    [Fact]
    public async Task Binance_listing_reads_the_tick_from_the_price_filter_and_ignores_unfollowed_underlyings()
    {
        var catalog = new BinanceOptionChainCatalog(ClientAnswering(BinanceOptions, BinanceOptionChainCatalog.BaseAddress), BitcoinOnly, FlagsWithDefaults);

        var chain = (await ChainsOf(catalog)).ShouldHaveSingleItem();

        chain.UnderlyingSymbol.ShouldBe("BTC");
        chain.VenueOptions.ShouldNotBeNull().ShouldHaveSingleItem().Listing
            .ShouldBe(new VenueListing("binance", "BTC-261225-85000-C", "USDT", 1m, 0.01m, TickSizeSchedule.Uniform(5m)));
    }
}
