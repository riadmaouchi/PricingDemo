using System.Diagnostics.CodeAnalysis;
using Duende.AccessTokenManagement;
using Instruments.Contracts.Grpc;
using InternalServices;
using MarketData.Adapters.FeedSharing;
using MarketData.Adapters.Publishing;
using MarketData.Adapters.Sources;
using MarketData.Adapters.Sources.Alpaca;
using MarketData.Adapters.Sources.OptionQuotes;
using MarketData.Adapters.Sources.Venues;
using MarketData.Contracts;
using MarketData.Entities;
using MarketData.UseCases;
using MarketData.UseCases.FeedSharing;
using Messaging;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace MarketData.Adapters;

public static class MarketDataAdaptersHostBuilderExtensions
{
    public static IHostApplicationBuilder AddMarketDataAdapters(this IHostApplicationBuilder builder)
    {
        builder.Services.TryAddSingleton(TimeProvider.System);
        builder.Services.Configure<MarketDataUnderlyingsOptions>(builder.Configuration.GetSection("MarketData"));
        builder.Services.Configure<SimulatedPriceSourceOptions>(builder.Configuration.GetSection("MarketData:Simulated"));
        builder.Services.Configure<DeribitPriceSourceOptions>(builder.Configuration.GetSection("MarketData:Deribit"));
        builder.Services.Configure<VenuePollingOptions>(builder.Configuration.GetSection("MarketData:Polling"));
        builder.Services.Configure<VenueStreamingOptions>(builder.Configuration.GetSection("MarketData:Streaming"));
        builder.Services.AddHttpClient();
        builder.Services.AddMetrics();
        builder.Services.TryAddSingleton<MarketDataMetrics>();
        builder.Services.TryAddSingleton<VenueSwitches>();
        builder.Services.TryAddSingleton<IRelayedUnderlyings, ConfiguredUnderlyings>();
        builder.Services.TryAddSingleton<IRelayRoundEnd, NothingAtTheEndOfARound>();
        builder.Services.AddMessagePackContracts(MarketDataMessagePack.Formatters);
        builder.AddFeedSharing();
        builder.Services.Configure<MarketDataEdgeOptions>(builder.Configuration.GetSection(MarketDataEdgeOptions.ConfigurationSectionName));

        var configuredSources = MarketDataUnderlyingsOptions.SourcesToRun(builder.Configuration.GetSection("MarketData:Sources").Get<string[]>());
        foreach (var sourceKind in configuredSources.Select(source => Enum.Parse<UnderlyingPriceSourceKind>(source, ignoreCase: true)).Distinct())
        {
            RegisterSource(builder.Services, sourceKind);
        }

        builder.Services.AddSingleton<IVenueSpotPublisher, MessagingVenueSpotPublisher>();
        builder.Services.AddSingleton<IVenueTradedVolumePublisher, MessagingVenueTradedVolumePublisher>();
        builder.Services.AddSingleton<RelayVenueSpotQuotes>();

        builder.Services.Configure<OptionQuoteSourceOptions>(builder.Configuration.GetSection("MarketData:OptionQuotes"));
        builder.Services.Configure<SimulatedOptionQuoteOptions>(builder.Configuration.GetSection(SimulatedOptionQuoteOptions.SectionName));
        if (configuredSources.Any(source => string.Equals(source, nameof(UnderlyingPriceSourceKind.Simulated), StringComparison.OrdinalIgnoreCase)))
        {
            builder.Services.AddSingleton<IOptionQuoteSource, SimulatedOptionQuoteSource>();
        }

        if (configuredSources.Any(source => string.Equals(source, nameof(UnderlyingPriceSourceKind.Deribit), StringComparison.OrdinalIgnoreCase)))
        {
            var delivery = builder.Configuration.GetSection("MarketData:OptionQuotes").Get<OptionQuoteSourceOptions>()?.Delivery ?? OptionQuoteDelivery.RealTime;
            if (delivery == OptionQuoteDelivery.RealTime)
            {
                builder.Services.AddSingleton<IOptionQuoteSource>(FollowingCrypto<DeribitOptionTickerSource>);
            }
            else
            {
                builder.Services.AddSingleton<IOptionQuoteSource>(FollowingCrypto<DeribitOptionQuoteSource>);
            }
        }

        var optionQuoteDelivery = builder.Configuration.GetSection("MarketData:OptionQuotes").Get<OptionQuoteSourceOptions>()?.Delivery ?? OptionQuoteDelivery.RealTime;
        if (optionQuoteDelivery == OptionQuoteDelivery.RealTime)
        {
            foreach (var optionVenue in OptionTickerStreamsOf(configuredSources))
            {
                builder.Services.AddSingleton<IOptionQuoteSource>(provider => ActivatorUtilities.CreateInstance<StreamingOptionQuoteSource>(provider, optionVenue, CryptoUnderlyingsOf(provider)));
            }
        }
        else
        {
            foreach (var optionVenue in OptionQuoteSnapshotsOf(configuredSources))
            {
                builder.Services.AddSingleton<IOptionQuoteSource>(provider => ActivatorUtilities.CreateInstance<PollingOptionQuoteSource>(provider, optionVenue, CryptoUnderlyingsOf(provider)));
            }
        }

        if (!configuredSources.Contains(nameof(UnderlyingPriceSourceKind.Simulated), StringComparer.OrdinalIgnoreCase))
        {
            builder.AddAlpacaIndexOptions();
        }

        builder.Services.AddSingleton<IOptionChainQuotesPublisher, MessagingOptionChainQuotesPublisher>();
        builder.Services.AddSingleton<RelayOptionChainQuotes>();
        return builder;
    }

    private static void AddAlpacaIndexOptions(this IHostApplicationBuilder builder)
    {
        var section = builder.Configuration.GetSection(AlpacaOptions.SectionName);
        if (section.Get<AlpacaOptions>() is not { HasKey: true } alpaca)
        {
            return;
        }

        builder.Services.Configure<AlpacaOptions>(section);
        builder.Services.PostConfigure<MarketDataUnderlyingsOptions>(underlyings => underlyings.Symbols = [.. underlyings.EffectiveSymbols.Union(AlpacaOptionChains.Underlyings)]);
        builder.Services.AddHttpClient(AlpacaOptionChains.VenueName, client =>
        {
            client.BaseAddress = alpaca.BaseAddress;
            client.DefaultRequestHeaders.Add("APCA-API-KEY-ID", alpaca.ApiKeyId);
            client.DefaultRequestHeaders.Add("APCA-API-SECRET-KEY", alpaca.ApiSecretKey);
        }).RedactLoggedHeaders(["APCA-API-KEY-ID", "APCA-API-SECRET-KEY"]);
        builder.Services.AddSingleton<IUnderlyingPriceSource>(provider =>
            ActivatorUtilities.CreateInstance<AlpacaIndexPriceSource>(provider, UnderlyingsTradedOnVenue.Alpaca(provider.GetRequiredService<IRelayedUnderlyings>())));
        builder.Services.AddSingleton<IOptionQuoteSource>(provider => ActivatorUtilities.CreateInstance<PollingOptionQuoteSource>(
            provider,
            ActivatorUtilities.CreateInstance<AlpacaOptionQuoteSnapshot>(provider),
            UnderlyingsTradedOnVenue.Alpaca(provider.GetRequiredService<IRelayedUnderlyings>())));
    }

    private static UnderlyingsTradedOnVenue CryptoUnderlyingsOf(IServiceProvider provider) =>
        UnderlyingsTradedOnVenue.Crypto(provider.GetRequiredService<IRelayedUnderlyings>());

    private static TSource FollowingCrypto<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TSource>(IServiceProvider provider) =>
        ActivatorUtilities.CreateInstance<TSource>(provider, CryptoUnderlyingsOf(provider));

    public const string FeedClaimsConnectionName = "market-data-claims";
    private static readonly ClientCredentialsClientName FeederServiceClientName = ClientCredentialsClientName.Parse("market-data-feeder");

    private static void AddFeedSharing(this IHostApplicationBuilder builder)
    {
        var section = builder.Configuration.GetSection(FeedSharingOptions.ConfigurationSectionName);
        builder.Services.Configure<FeedSharingOptions>(section);
        var sharing = section.Get<FeedSharingOptions>() ?? new FeedSharingOptions();
        if (!sharing.Enabled)
        {
            return;
        }

        var addresses = builder.Configuration.GetSection(InternalServiceAddresses.ConfigurationSectionName).Get<InternalServiceAddresses>()
            ?? new InternalServiceAddresses();
        builder.AddServiceAuthentication(FeederServiceClientName, "instruments.read");
        builder.Services.AddInternalServiceClient(addresses.InstrumentsGrpc, FeederServiceClientName,
            callInvoker => new OptionChainCatalogService.OptionChainCatalogServiceClient(callInvoker));
        builder.AddKeyedRedisClient(FeedClaimsConnectionName);
        builder.Services.AddSingleton<IInstrumentFeedClaims>(provider =>
            new ValkeyInstrumentFeedClaims(provider.GetRequiredKeyedService<IConnectionMultiplexer>(FeedClaimsConnectionName)));
        builder.Services.AddSingleton<IInstrumentFeedCatalog, InstrumentsFeedCatalog>();
        builder.Services.AddSingleton(provider => new ShareInstrumentFeeds(
            provider.GetRequiredService<IInstrumentFeedClaims>(),
            provider.GetRequiredService<IInstrumentFeedCatalog>(),
            FeederPair.OfReplica(sharing.ReplicaOrdinal),
            FeedSharingRules.Default,
            provider.GetRequiredService<TimeProvider>()));
        builder.Services.Replace(ServiceDescriptor.Singleton<IRelayRoundEnd>(provider => provider.GetRequiredService<ShareInstrumentFeeds>()));
        builder.Services.Replace(ServiceDescriptor.Singleton<IRelayedUnderlyings>(provider => new SharedUnderlyings(provider.GetRequiredService<ShareInstrumentFeeds>().Assigned)));
        if (builder.Configuration.GetSection(MarketDataEdgeOptions.ConfigurationSectionName).Get<MarketDataEdgeOptions>() is { Enabled: true })
        {
            builder.Services.AddHostedService(provider => ActivatorUtilities.CreateInstance<OptionChainQuotesEdge>(
                provider, provider.GetRequiredKeyedService<IConnectionMultiplexer>(FeedClaimsConnectionName)));
        }
    }

    public static IReadOnlyList<IVenueOptionTickerStream> OptionTickerStreamsOf(IEnumerable<string> configuredSources) =>
        [.. configuredSources
            .Select(source => Enum.Parse<UnderlyingPriceSourceKind>(source, ignoreCase: true))
            .Distinct()
            .Select(OptionTickerStreamOf)
            .OfType<IVenueOptionTickerStream>()];

    public static IReadOnlyList<IVenueOptionQuoteSnapshot> OptionQuoteSnapshotsOf(IEnumerable<string> configuredSources) =>
        [.. configuredSources
            .Select(source => Enum.Parse<UnderlyingPriceSourceKind>(source, ignoreCase: true))
            .Distinct()
            .Select(OptionQuoteSnapshotOf)
            .OfType<IVenueOptionQuoteSnapshot>()];

    private static IVenueOptionQuoteSnapshot? OptionQuoteSnapshotOf(UnderlyingPriceSourceKind sourceKind) => sourceKind switch
    {
        UnderlyingPriceSourceKind.Binance => new BinanceOptionQuoteSnapshot(),
        UnderlyingPriceSourceKind.Bybit => new BybitOptionQuoteSnapshot(),
        UnderlyingPriceSourceKind.Okx => new OkxOptionQuoteSnapshot(),
        _ => null,
    };

    private static IVenueOptionTickerStream? OptionTickerStreamOf(UnderlyingPriceSourceKind sourceKind) => sourceKind switch
    {
        UnderlyingPriceSourceKind.Binance => new BinanceOptionTickerStream(),
        UnderlyingPriceSourceKind.Bybit => new BybitOptionTickerStream(),
        UnderlyingPriceSourceKind.Okx => new OkxOptionTickerStream(),
        _ => null,
    };

    private static void RegisterSource(IServiceCollection services, UnderlyingPriceSourceKind sourceKind)
    {
        switch (sourceKind)
        {
            case UnderlyingPriceSourceKind.Simulated:
                services.AddSingleton<IUnderlyingPriceSource, SimulatedUnderlyingPriceSource>();
                break;
            case UnderlyingPriceSourceKind.Deribit:
                services.AddSingleton<IUnderlyingPriceSource, DeribitUnderlyingPriceSource>();
                break;
            default:
                services.AddSingleton<IUnderlyingPriceSource>(provider =>
                    provider.GetRequiredService<IOptions<VenueStreamingOptions>>().Value.Delivery == VenuePriceDelivery.RealTime
                        ? ActivatorUtilities.CreateInstance<StreamingVenuePriceSource>(provider, CreateVenuePriceStream(sourceKind), CryptoUnderlyingsOf(provider))
                        : ActivatorUtilities.CreateInstance<PollingVenuePriceSource>(provider, CreateVenuePriceReader(sourceKind), CryptoUnderlyingsOf(provider)));
                break;
        }
    }

    private static IVenuePriceStream CreateVenuePriceStream(UnderlyingPriceSourceKind sourceKind) => sourceKind switch
    {
        UnderlyingPriceSourceKind.Binance => new BinancePriceStream(),
        UnderlyingPriceSourceKind.Bybit => new BybitPriceStream(),
        UnderlyingPriceSourceKind.Okx => new OkxPriceStream(),
        UnderlyingPriceSourceKind.Coinbase => new CoinbasePriceStream(),
        UnderlyingPriceSourceKind.Kraken => new KrakenPriceStream(),
        UnderlyingPriceSourceKind.Bitstamp => new BitstampPriceStream(),
        _ => throw new InvalidOperationException($"{sourceKind} has no spot price stream."),
    };

    private static IVenuePriceReader CreateVenuePriceReader(UnderlyingPriceSourceKind sourceKind) => sourceKind switch
    {
        UnderlyingPriceSourceKind.Binance => new BinanceSpotPriceReader(),
        UnderlyingPriceSourceKind.Bybit => new BybitSpotPriceReader(),
        UnderlyingPriceSourceKind.Okx => new OkxIndexPriceReader(),
        UnderlyingPriceSourceKind.Coinbase => new CoinbaseSpotPriceReader(),
        UnderlyingPriceSourceKind.Kraken => new KrakenSpotPriceReader(),
        UnderlyingPriceSourceKind.Bitstamp => new BitstampSpotPriceReader(),
        _ => throw new InvalidOperationException($"{sourceKind} is not a polled venue."),
    };
}
