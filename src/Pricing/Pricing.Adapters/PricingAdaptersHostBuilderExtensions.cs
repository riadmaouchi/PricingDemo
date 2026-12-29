using Duende.AccessTokenManagement;
using Instruments.Contracts;
using Instruments.Contracts.Grpc;
using InternalServices;
using MarketData.Contracts;
using MarketHistory.Contracts.Grpc;
using MarketNews.Contracts.Grpc;
using Messaging;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Positions.Contracts.Grpc;
using Pricing.Adapters.Catalogs;
using Pricing.Adapters.MessageHandlers;
using Pricing.UseCases;
using PricingParameters.Contracts;
using PricingParameters.Contracts.Grpc;

namespace Pricing.Adapters;

public static class PricingAdaptersHostBuilderExtensions
{
    public const string PricingConsumerGroup = "pricing-engine";

    private static readonly ClientCredentialsClientName ServiceClientName = ClientCredentialsClientName.Parse("pricing-engine");

    public static IHostApplicationBuilder AddReferenceDataOfThePricing(this IHostApplicationBuilder builder)
    {
        var addresses = builder.Configuration.GetSection(InternalServiceAddresses.ConfigurationSectionName).Get<InternalServiceAddresses>()
            ?? new InternalServiceAddresses();
        builder.Services.AddSingleton(addresses);
        builder.AddServiceAuthentication(ServiceClientName, ScopesReaching(addresses));
        builder.Services.AddInternalServiceClient(addresses.InstrumentsGrpc, ServiceClientName,
            callInvoker => new OptionChainCatalogService.OptionChainCatalogServiceClient(callInvoker));
        builder.Services.AddInternalServiceClient(addresses.PricingParametersGrpc, ServiceClientName,
            callInvoker => new UnderlyingPricingParametersService.UnderlyingPricingParametersServiceClient(callInvoker));
        if (addresses.MarketHistoryGrpc is { } marketHistory)
        {
            builder.Services.AddInternalServiceClient(marketHistory, ServiceClientName,
                callInvoker => new MarketHistoryService.MarketHistoryServiceClient(callInvoker));
        }

        if (addresses.MarketNewsGrpc is { } marketNews)
        {
            builder.Services.AddInternalServiceClient(marketNews, ServiceClientName,
                callInvoker => new EconomicCalendarService.EconomicCalendarServiceClient(callInvoker));
        }

        if (addresses.PositionsGrpc is { } positions)
        {
            builder.Services.AddInternalServiceClient(positions, ServiceClientName, callInvoker => new DeskBookService.DeskBookServiceClient(callInvoker));
        }

        builder.Services.AddSingleton<IOptionExpirySchedule, ListedProductExpirySchedule>();
        builder.Services.AddTransient<IListedOptionChainCatalog, GrpcListedOptionChainCatalog>();
        builder.Services.AddTransient<IUnderlyingPricingParametersCatalog, GrpcUnderlyingPricingParametersCatalog>();
        return builder;
    }

    public static IHostApplicationBuilder AddMarketDataOfThePricing(this IHostApplicationBuilder builder)
    {
        builder.Services.AddMessagePackContracts(MarketDataMessagePack.Formatters);
        builder.Services.AddMessageContracts(InstrumentsMessagesJsonContext.Default);
        builder.Services.AddMessageContracts(PricingParametersMessagesJsonContext.Default);
        builder.Services.AddSingleton<MarketDataIngestion>();
        builder.Services.AddMessageHandler<VenueSpotTick, VenueSpotTickHandler>(
            new Subscription(MarketDataTopics.VenueSpotTicks, PricingConsumerGroup, ConsumptionMode.Competing));
        builder.Services.AddMessageHandler<VenueTradedSecond, VenueTradedSecondHandler>(
            new Subscription(MarketDataTopics.VenueTradedVolume, PricingConsumerGroup, ConsumptionMode.Competing));
        builder.Services.AddMessageHandler<UnderlyingPricingParametersChanged, UnderlyingPricingParametersChangedHandler>(
            new Subscription(PricingParametersTopics.UnderlyingPricingParametersChanged, PricingConsumerGroup, ConsumptionMode.Competing));
        builder.Services.AddMessageHandler<OptionChainQuotesTick, OptionChainQuotesTickHandler>(
            new Subscription(MarketDataTopics.OptionChainQuotes, PricingConsumerGroup, ConsumptionMode.Competing));
        builder.Services.AddMessageHandler<OptionChainRevised, OptionChainRevisedHandler>(
            new Subscription(InstrumentsTopics.OptionChainRevised, PricingConsumerGroup, ConsumptionMode.Competing));
        return builder;
    }

    public static string ScopesReaching(InternalServiceAddresses addresses) =>
        string.Join(' ', (string[])
        [
            "instruments.read",
            "pricing-parameters.read",
            .. addresses.MarketHistoryGrpc is null ? (string[])[] : ["market-history.read"],
            .. addresses.MarketNewsGrpc is null ? (string[])[] : ["market-news.read"],
            .. addresses.PositionsGrpc is null ? (string[])[] : ["positions.read"],
        ]);
}
