using System.Reflection;
using ArchUnitNET.Loader;

namespace Architecture.Tests;

public static class PlatformArchitecture
{
    public static readonly string[] BoundedContexts = ["Instruments", "PricingParameters", "MarketData", "Pricing", "Quoting", "Positions", "TokenLedger", "MarketHistory", "MarketNews", "TraderAgent", "RequestHistory"];

    public static readonly string[] BoundedContextsWithUseCases = ["Instruments", "PricingParameters", "MarketData", "Pricing", "Quoting", "Positions", "TokenLedger", "MarketHistory", "MarketNews", "TraderAgent", "RequestHistory"];

    public static readonly Assembly[] PlatformAssemblies =
    [
        .. new[]
        {
            typeof(Instruments.Entities.OptionContract),
            typeof(Instruments.UseCases.ListOptionChain),
            typeof(Instruments.Adapters.InstrumentsAdaptersHostBuilderExtensions),
            typeof(Instruments.Contracts.InstrumentsTopics),
            typeof(Instruments.Api.InstrumentsApiScopes),
            typeof(PricingParameters.Entities.UnderlyingPricingParameters),
            typeof(PricingParameters.UseCases.SetUnderlyingPricingParameters),
            typeof(PricingParameters.Adapters.PricingParametersAdaptersHostBuilderExtensions),
            typeof(PricingParameters.Contracts.PricingParametersTopics),
            typeof(PricingParameters.Api.PricingParametersApiScopes),
            typeof(MarketData.Entities.VenueSpotBook),
            typeof(MarketData.UseCases.RelayVenueSpotQuotes),
            typeof(MarketData.Adapters.MarketDataAdaptersHostBuilderExtensions),
            typeof(MarketData.Contracts.MarketDataTopics),
            typeof(MarketData.Feeder.UnderlyingPriceRelayService),
            typeof(Pricing.Entities.BlackScholesModel),
            typeof(Pricing.UseCases.OptionChainPricingSheet),
            typeof(Pricing.Contracts.IOptionChainGrain),
            typeof(Pricing.Grains.OptionChainGrain),
            typeof(Pricing.Adapters.PricingAdaptersHostBuilderExtensions),
            typeof(Pricing.Silo.KubernetesEnvironment),
            typeof(Quoting.Entities.QuoteStream),
            typeof(Quoting.Contracts.IQuoteStreamGrain),
            typeof(Quoting.Grains.QuoteStreamGrain),
            typeof(Quoting.UseCases.CompareHedges),
            typeof(Quoting.Adapters.RecordedMarketBenchmarks),
            typeof(Quoting.Backtester.BacktesterScopes),
            typeof(TokenLedger.Entities.TokenMovement),
            typeof(TokenLedger.UseCases.ITokenLedger),
            typeof(TokenLedger.Adapters.TokenLedgerAdaptersHostBuilderExtensions),
            typeof(TokenLedger.Api.TokenLedgerApiScopes),
            typeof(Positions.Entities.OptionPosition),
            typeof(Positions.UseCases.BookExecutedTrade),
            typeof(Positions.Contracts.Grpc.DeliveryPriceService),
            typeof(Positions.Adapters.PositionsAdaptersHostBuilderExtensions),
            typeof(Positions.Api.PositionsApiScopes),
            typeof(MarketHistory.Entities.RecordedSpotTick),
            typeof(MarketHistory.UseCases.RecordMarket),
            typeof(MarketHistory.Contracts.Grpc.MarketHistoryGrpcValues),
            typeof(MarketHistory.Adapters.MarketHistoryAdaptersHostBuilderExtensions),
            typeof(MarketHistory.Recorder.MarketHistoryScopes),
            typeof(MarketNews.Entities.EconomicEvent),
            typeof(MarketNews.UseCases.RefreshEconomicCalendar),
            typeof(MarketNews.Adapters.MarketNewsAdaptersHostBuilderExtensions),
            typeof(MarketNews.Api.MarketNewsApiScopes),
            typeof(MarketNews.Contracts.Grpc.EconomicCalendarService),
            typeof(TraderAgent.Entities.TraderQuestion),
            typeof(TraderAgent.UseCases.AnswerTrader),
            typeof(TraderAgent.Adapters.TraderAgentHostBuilderExtensions),
            typeof(TraderAgent.Api.AssistantEndpoints),
            typeof(RequestHistory.Entities.ArchivedRequest),
            typeof(RequestHistory.UseCases.ReadSettledRequests),
            typeof(RequestHistory.Contracts.Grpc.RequestHistoryGrpcValues),
            typeof(RequestHistory.Adapters.RequestHistoryAdaptersHostBuilderExtensions),
            typeof(RequestHistory.Api.RequestHistoryApiScopes),
            typeof(Gateway.OptionChainStreaming.OptionChainFeeds),
            typeof(Messaging.IMessageTransport),
            typeof(Messaging.Nats.NatsMessageTransport),
            typeof(Messaging.KafkaProtocol.KafkaProtocolMessageTransport),
            typeof(Messaging.Redpanda.RedpandaTransportHostBuilderExtensions),
            typeof(Messaging.EventHubs.EventHubsNamespace),
            typeof(Messaging.RabbitMq.RabbitMqMessageTransport),
            typeof(Messaging.Outbox.IOutbox),
            typeof(Messaging.Transports.MessagingTransportKind),
        }.Select(type => type.Assembly).Distinct(),
    ];

    public static readonly ArchUnitNET.Domain.Architecture Loaded = new ArchLoader().LoadAssemblies(PlatformAssemblies).Build();
}
