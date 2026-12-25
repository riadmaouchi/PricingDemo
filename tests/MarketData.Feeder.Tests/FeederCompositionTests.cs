using MarketData.Adapters;
using MarketData.Adapters.Sources.Alpaca;
using MarketData.Adapters.Sources.OptionQuotes;
using MarketData.Entities;
using MarketData.UseCases;
using MarketData.UseCases.FeedSharing;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace MarketData.Feeder.Tests;

public sealed class FeederCompositionTests
{
    private sealed class FeederWithoutBackgroundWork(string optionQuoteDelivery = "RealTime", bool sharesFeeds = false, int replicaOrdinal = 0, bool forwardsAcrossTheLink = false, string? firstSource = null, bool hasAlpacaKey = false) : WebApplicationFactory<Program>
    {
        public IReadOnlyList<ServiceDescriptor> HostedServices { get; private set; } = [];

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            if (sharesFeeds)
            {
                builder.UseSetting("MarketData:Sharing:Enabled", "true");
                builder.UseSetting("MarketData:Sharing:ReplicaOrdinal", replicaOrdinal.ToString(System.Globalization.CultureInfo.InvariantCulture));
                builder.UseSetting("ConnectionStrings:market-data-claims", "localhost:6379,abortConnect=false");
                builder.UseSetting("InternalServices:InstrumentsGrpc", "dns:///instruments-api-grpc:8081");
                builder.UseSetting("ServiceAuthentication:ClientSecret", "composition-test-secret");
                builder.UseSetting("MarketData:Edge:Enabled", forwardsAcrossTheLink ? "true" : "false");
            }

            if (firstSource is not null)
            {
                builder.UseSetting("MarketData:Sources:0", firstSource);
            }

            if (hasAlpacaKey)
            {
                builder.UseSetting("MarketData:Alpaca:ApiKeyId", "composition-key");
                builder.UseSetting("MarketData:Alpaca:ApiSecretKey", "composition-secret");
            }

            builder.UseSetting("MarketData:OptionQuotes:Delivery", optionQuoteDelivery);
            builder.UseSetting("ConnectionStrings:messaging", "nats://localhost:4222");
            builder.UseSetting("ConnectionStrings:flagd", "http://localhost:8013");
            builder.ConfigureTestServices(services => HostedServices = [.. services.Where(service => service.ServiceType == typeof(IHostedService))]);
            builder.ConfigureTestServices(services => services.RemoveAll<IHostedService>());
        }
    }

    [Fact]
    public void Every_service_of_the_feeder_respects_its_lifetime_when_built_with_development_validation()
    {
        using var feeder = new FeederWithoutBackgroundWork();

        var relay = feeder.Services.GetRequiredService<RelayVenueSpotQuotes>();
        var optionQuotesRelay = feeder.Services.GetRequiredService<RelayOptionChainQuotes>();

        relay.ShouldNotBeNull();
        optionQuotesRelay.ShouldNotBeNull();
        feeder.Services.GetServices<IOptionQuoteSource>().Select(source => source.Venue).ShouldBe(["deribit", "binance", "bybit", "okx"], ignoreOrder: true);
        feeder.Services.GetServices<IUnderlyingPriceSource>().Count().ShouldBe(7);
    }

    [Fact]
    public void A_simulated_market_runs_alone_even_when_the_configuration_only_replaces_the_first_source()
    {
        using var feeder = new FeederWithoutBackgroundWork(firstSource: "Simulated");

        feeder.Services.GetServices<IOptionQuoteSource>().Select(source => source.Venue).ShouldBe(["simulated"]);
        feeder.Services.GetServices<IUnderlyingPriceSource>().Count().ShouldBe(1);
    }

    [Fact]
    public void An_alpaca_key_adds_the_index_options_and_the_index_to_the_live_market()
    {
        using var withoutKey = new FeederWithoutBackgroundWork();
        using var feeder = new FeederWithoutBackgroundWork(hasAlpacaKey: true);

        feeder.Services.GetServices<IOptionQuoteSource>().Select(source => source.Venue).ShouldBe(["deribit", "binance", "bybit", "okx", "alpaca"], ignoreOrder: true);
        feeder.Services.GetServices<IUnderlyingPriceSource>().OfType<AlpacaIndexPriceSource>().ShouldHaveSingleItem();
        feeder.Services.GetRequiredService<IRelayedUnderlyings>().CurrentSpotUnderlyings().ShouldBe([.. withoutKey.Services.GetRequiredService<IRelayedUnderlyings>().CurrentSpotUnderlyings(), "SPX"]);
        var client = feeder.Services.GetRequiredService<IHttpClientFactory>().CreateClient("alpaca");
        client.DefaultRequestHeaders.GetValues("APCA-API-KEY-ID").ShouldBe(["composition-key"]);
        client.DefaultRequestHeaders.GetValues("APCA-API-SECRET-KEY").ShouldBe(["composition-secret"]);
    }

    [Fact]
    public void A_simulated_market_never_reads_alpaca_even_with_a_key()
    {
        using var feeder = new FeederWithoutBackgroundWork(firstSource: "Simulated", hasAlpacaKey: true);

        feeder.Services.GetServices<IOptionQuoteSource>().Select(source => source.Venue).ShouldBe(["simulated"]);
        feeder.Services.GetServices<IUnderlyingPriceSource>().Count().ShouldBe(1);
    }

    [Fact]
    public void Polling_option_quotes_reads_every_venue_by_rest_instead_of_streaming_it()
    {
        using var feeder = new FeederWithoutBackgroundWork("Polling");

        var sources = feeder.Services.GetServices<IOptionQuoteSource>().ToArray();

        sources.Select(source => source.Venue).ShouldBe(["deribit", "binance", "bybit", "okx"], ignoreOrder: true);
        sources.Where(source => source.Venue != "deribit").ShouldAllBe(source => source is PollingOptionQuoteSource);
    }

    [Fact]
    public void A_feeder_sharing_its_feeds_follows_the_feeds_of_its_pair_and_races_at_the_end_of_each_round()
    {
        using var feeder = new FeederWithoutBackgroundWork(sharesFeeds: true, replicaOrdinal: 5);

        var sharing = feeder.Services.GetRequiredService<ShareInstrumentFeeds>();

        sharing.Pair.ShouldBe(new FeederPair(2));
        feeder.Services.GetRequiredService<IRelayRoundEnd>().ShouldBeSameAs(sharing);
        feeder.Services.GetRequiredService<IRelayedUnderlyings>().ShouldBeOfType<SharedUnderlyings>();
        feeder.Services.GetRequiredService<RelayOptionChainQuotes>().ShouldNotBeNull();
    }

    [Fact]
    public void A_feeder_not_sharing_its_feeds_relays_the_configured_underlyings_as_before()
    {
        using var feeder = new FeederWithoutBackgroundWork();

        feeder.Services.GetRequiredService<IRelayedUnderlyings>().ShouldBeOfType<ConfiguredUnderlyings>();
        feeder.Services.GetRequiredService<IRelayRoundEnd>().ShouldBeOfType<NothingAtTheEndOfARound>();
    }

    [Fact]
    public void Only_a_feeder_told_to_forward_across_the_link_runs_the_edge()
    {
        using var withEdge = new FeederWithoutBackgroundWork(sharesFeeds: true, forwardsAcrossTheLink: true);
        using var withoutEdge = new FeederWithoutBackgroundWork(sharesFeeds: true);

        _ = withEdge.Services;
        _ = withoutEdge.Services;

        withEdge.HostedServices.Count(service => service.ImplementationFactory is not null && service.ServiceType == typeof(IHostedService))
            .ShouldBe(withoutEdge.HostedServices.Count(service => service.ImplementationFactory is not null && service.ServiceType == typeof(IHostedService)) + 1);
    }
}
