using Instruments.Adapters.Catalogs;
using Instruments.Entities;
using Instruments.UseCases;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Instruments.Adapters.Tests;

public sealed class SimulatedOptionChainCatalogTests
{
    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static SimulatedOptionChainCatalog CatalogOn(DateTimeOffset now, SimulatedOptionCatalogOptions? options = null) =>
        new(Options.Create(options ?? new SimulatedOptionCatalogOptions { Enabled = true }), new FixedTime(now));

    [Fact]
    public void Expiries_are_the_next_fridays_then_the_last_friday_of_the_following_months()
    {
        SimulatedOptionChainCatalog.ExpiriesAfter(new DateOnly(2026, 12, 19), 4, 2).ShouldBe(
        [
            new DateOnly(2026, 12, 25),
            new DateOnly(2027, 1, 1),
            new DateOnly(2027, 1, 8),
            new DateOnly(2027, 1, 15),
            new DateOnly(2027, 1, 29),
            new DateOnly(2027, 2, 26),
        ]);
        SimulatedOptionChainCatalog.ExpiriesAfter(new DateOnly(2026, 12, 18), 1, 0).ShouldBe([new DateOnly(2026, 12, 25)]);
        SimulatedOptionChainCatalog.ExpiriesAfter(new DateOnly(2026, 12, 17), 2, 1).ShouldBe([new DateOnly(2026, 12, 18), new DateOnly(2026, 12, 25), new DateOnly(2027, 1, 29)]);
    }

    [Fact]
    public async Task Every_chain_lists_a_call_and_a_put_per_strike_from_half_to_one_and_a_half_times_the_reference_on_the_simulated_venue()
    {
        var chains = await CatalogOn(new DateTimeOffset(2026, 12, 19, 9, 0, 0, TimeSpan.Zero)).ListAvailableChainsAsync(TestContext.Current.CancellationToken).ToListAsync(TestContext.Current.CancellationToken);

        chains.Select(chain => chain.UnderlyingSymbol).Distinct().ShouldBe(["BTC", "ETH", "SPX"]);
        chains.Count.ShouldBe(18);
        var christmas = chains.First(chain => chain.UnderlyingSymbol == "BTC");
        christmas.ExpiryDate.ShouldBe(new DateOnly(2026, 12, 25));
        christmas.Strikes.First().ShouldBe(30_000m);
        christmas.Strikes.Last().ShouldBe(90_000m);
        christmas.Strikes.Count.ShouldBe(61);
        christmas.VenueOptions!.Count.ShouldBe(122);
        var call = christmas.VenueOptions!.First(option => option is { Strike: 60_000m, Right: OptionRight.Call });
        call.Listing.ShouldBe(new VenueListing("simulated", "SIM-BTC-25DEC26-60000-C", "USD", 1m, 0.1m, new TickSizeSchedule(0.5m, [])));
        chains.First(chain => chain.UnderlyingSymbol == "ETH").Strikes.First().ShouldBe(1_500m);
    }

    [Fact]
    public async Task An_index_expiry_falling_on_an_exchange_holiday_is_listed_on_the_trading_day_before()
    {
        var chains = await CatalogOn(new DateTimeOffset(2026, 12, 19, 9, 0, 0, TimeSpan.Zero)).ListAvailableChainsAsync(TestContext.Current.CancellationToken).ToListAsync(TestContext.Current.CancellationToken);

        chains.Where(chain => chain.UnderlyingSymbol == "SPX").Select(chain => chain.ExpiryDate).ShouldBe(
        [
            new DateOnly(2026, 12, 24),
            new DateOnly(2026, 12, 31),
            new DateOnly(2027, 1, 8),
            new DateOnly(2027, 1, 15),
            new DateOnly(2027, 1, 29),
            new DateOnly(2027, 2, 26),
        ]);
    }

    [Fact]
    public async Task The_same_day_lists_the_same_chains_and_configured_underlyings_replace_the_defaults()
    {
        var morning = await CatalogOn(new DateTimeOffset(2026, 12, 19, 1, 0, 0, TimeSpan.Zero)).ListAvailableChainsAsync(TestContext.Current.CancellationToken).ToListAsync(TestContext.Current.CancellationToken);
        var evening = await CatalogOn(new DateTimeOffset(2026, 12, 19, 23, 0, 0, TimeSpan.Zero)).ListAvailableChainsAsync(TestContext.Current.CancellationToken).ToListAsync(TestContext.Current.CancellationToken);
        morning.Select(chain => (chain.UnderlyingSymbol, chain.ExpiryDate, chain.Strikes.Count)).ShouldBe(evening.Select(chain => (chain.UnderlyingSymbol, chain.ExpiryDate, chain.Strikes.Count)));

        var solana = new SimulatedOptionCatalogOptions
        {
            Enabled = true,
            WeeklyExpiries = 1,
            MonthlyExpiries = 0,
            LowestStrikeShare = 0.9m,
            HighestStrikeShare = 1.1m,
            Underlyings = [new SimulatedUnderlyingListing { Symbol = "SOL", ReferencePrice = 150m, StrikeStep = 5m }],
        };
        var chain = (await CatalogOn(new DateTimeOffset(2026, 12, 19, 9, 0, 0, TimeSpan.Zero), solana).ListAvailableChainsAsync(TestContext.Current.CancellationToken).ToListAsync(TestContext.Current.CancellationToken)).ShouldHaveSingleItem();
        chain.Strikes.ShouldBe([135m, 140m, 145m, 150m, 155m, 160m, 165m]);
        SimulatedOptionChainCatalog.VenueSymbolOf("SOL", new DateOnly(2027, 1, 8), 2.5m, OptionRight.Put).ShouldBe("SIM-SOL-08JAN27-2.5-P");
        CatalogOn(DateTimeOffset.UnixEpoch).VenueName.ShouldBe("simulated");
    }

    [Theory]
    [InlineData("true", new[] { "simulated" })]
    [InlineData("false", new[] { "deribit", "okx", "bybit", "binance" })]
    [InlineData(null, new[] { "deribit", "okx", "bybit", "binance" })]
    public void The_simulated_venue_replaces_every_real_venue_when_it_is_switched_on(string? simulated, string[] venues)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            [$"{SimulatedOptionCatalogOptions.SectionName}:Enabled"] = simulated,
        }).Build();
        var registered = new ServiceCollection()
            .AddSingleton<TimeProvider>(new FixedTime(DateTimeOffset.UnixEpoch))
            .AddSingleton<OpenFeature.IFeatureClient>(OpenFeature.Api.Instance.GetClient())
            .AddOptionChainCatalogs(configuration);

        using var services = registered.BuildServiceProvider();

        services.GetServices<IOptionChainCatalog>().Select(catalog => catalog.VenueName).ShouldBe(venues);
    }

    [Theory]
    [InlineData("true", "secret", new[] { "simulated" })]
    [InlineData("false", "secret", new[] { "deribit", "okx", "bybit", "binance", "alpaca" })]
    [InlineData("false", "", new[] { "deribit", "okx", "bybit", "binance" })]
    public void Index_options_are_listed_once_both_parts_of_the_alpaca_key_are_given_and_never_next_to_the_simulated_venue(string simulated, string secret, string[] venues)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            [$"{SimulatedOptionCatalogOptions.SectionName}:Enabled"] = simulated,
            [$"{AlpacaCatalogOptions.SectionName}:ApiKeyId"] = "key",
            [$"{AlpacaCatalogOptions.SectionName}:ApiSecretKey"] = secret,
        }).Build();
        using var services = new ServiceCollection()
            .AddSingleton<TimeProvider>(new FixedTime(DateTimeOffset.UnixEpoch))
            .AddSingleton<OpenFeature.IFeatureClient>(OpenFeature.Api.Instance.GetClient())
            .AddOptionChainCatalogs(configuration)
            .BuildServiceProvider();

        services.GetServices<IOptionChainCatalog>().Select(catalog => catalog.VenueName).ShouldBe(venues);
        if (venues.Contains("alpaca"))
        {
            var client = services.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(AlpacaOptionChainCatalog));
            client.DefaultRequestHeaders.GetValues("APCA-API-KEY-ID").ShouldBe(["key"]);
            client.DefaultRequestHeaders.GetValues("APCA-API-SECRET-KEY").ShouldBe(["secret"]);
        }
    }
}

