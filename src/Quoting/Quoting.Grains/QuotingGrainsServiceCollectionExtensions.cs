using MarketHistory.Contracts.Grpc;
using MarketNews.Contracts.Grpc;
using Messaging;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Positions.Contracts.Grpc;
using Pricing.Contracts;
using PricingParameters.Contracts.Grpc;
using Quoting.Adapters;
using Quoting.Adapters.OrderBooks;
using Quoting.Contracts;
using Quoting.UseCases;
using RequestHistory.Contracts;

namespace Quoting.Grains;

public static class QuotingGrainsServiceCollectionExtensions
{
    public static bool KeepsRequestsAsSnapshots(this IConfiguration configuration) =>
        configuration.GetSection(QuotingGrainOptions.ConfigurationSectionName).GetValue("RequestMemory", RequestMemoryKind.Journal) is RequestMemoryKind.Snapshot;

    public static IServiceCollection AddQuotingGrainServices(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<QuotingGrainOptions>()
            .Bind(configuration.GetSection(QuotingGrainOptions.ConfigurationSectionName))
            .Validate(options => options.EventWindow.IsValid, "Prices widen at most two hours before and two hours after an economic event.");
        services.AddMessageContracts(QuotingMessagesJsonContext.Default);
        services.AddMessageContracts(DeskDecisionMessagesJsonContext.Default);
        services.TryAddSingleton<IQuoteRequestJournalRetention, JournalsKeptForever>();
        services.TryAddScoped<RequestKeeping>();
        services.TryAddScoped<RuledPricing>();
        services.TryAddSingleton<IOptionExpirySchedule, ListedProductExpirySchedule>();
        services.TryAddSingleton<IContractMultipliers, ListedProductContractMultipliers>();
        services.AddMetrics();
        services.TryAddSingleton<QuotingMetrics>();
        services.AddOptions<HedgeOrderBooksOptions>()
            .Bind(configuration.GetSection(HedgeOrderBooksOptions.ConfigurationSectionName))
            .Validate(books => books.AreFeesValid, "A taker or maker fee names a venue whose order book is read and is a share of the amount traded, from 0 to less than 0.1.")
            .Validate(books => books.NeverMixesRealAndSimulatedBooks, "Hedges meet the public order books or simulated ones, never both.")
            .Validate(books => books.RefusesOnlyWhenSimulated, "Only a venue of the simulated order books can be told to refuse every order.")
            .Validate(books => books.ReadTimeout > TimeSpan.Zero, "The order books are read within a positive timeout.");
        services.AddHttpClient(PublicVenueOrderBooks.HttpClientName);
        if (configuration.GetSection(HedgeOrderBooksOptions.ConfigurationSectionName).GetValue<bool>(nameof(HedgeOrderBooksOptions.Simulated)))
        {
            services.TryAddSingleton<IVenueOrderBooks>(provider => new SimulatedVenueOrderBooks(provider.GetRequiredService<IGrainFactory>(), provider.GetRequiredService<IOptions<HedgeOrderBooksOptions>>()));
        }

        services.TryAddSingleton<IVenueOrderBooks, PublicVenueOrderBooks>();
        services.TryAddSingleton<IHedgeVenue>(provider => new SimulatedHedgeVenue(provider.GetRequiredService<IGrainFactory>(), provider.GetRequiredService<IOptions<HedgeOrderBooksOptions>>()));
        services.TryAddSingleton(provider => new DollarOrderBooks(provider.GetRequiredService<IGrainFactory>(), provider.GetRequiredService<IVenueOrderBooks>()));
        services.TryAddSingleton<IVenueOrderEntry>(provider => new SimulatedOrderEntry(provider.GetRequiredService<DollarOrderBooks>(), provider.GetRequiredService<IOptions<HedgeOrderBooksOptions>>().Value.RefusingVenue));
        services.TryAddSingleton(provider => new RecordedMarketBenchmarks(
            provider.GetService<MarketHistoryService.MarketHistoryServiceClient>(),
            provider.GetRequiredService<ILogger<RecordedMarketBenchmarks>>()));
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IMarketDayHistory>(provider => new MarketDaysOfThePricingParameters(
            provider.GetService<UnderlyingPricingParametersService.UnderlyingPricingParametersServiceClient>(),
            provider.GetRequiredService<TimeProvider>(),
            provider.GetRequiredService<ILogger<MarketDaysOfThePricingParameters>>()));
        services.TryAddSingleton(provider => new EconomicEventScheduleOfTheMarketNews(
            provider.GetService<EconomicCalendarService.EconomicCalendarServiceClient>(),
            provider.GetRequiredService<TimeProvider>(),
            provider.GetRequiredService<ILogger<EconomicEventScheduleOfTheMarketNews>>()));
        services.TryAddSingleton<IEconomicEventSchedule>(provider => provider.GetRequiredService<EconomicEventScheduleOfTheMarketNews>());
        services.AddHostedService(provider => provider.GetRequiredService<EconomicEventScheduleOfTheMarketNews>());
        services.AddHostedService(provider => new DeskExposureReconciliation(
            provider.GetService<DeskBookService.DeskBookServiceClient>() is { } deskBook
                ? new OpenPositionsOfTheDeskBook(deskBook, provider.GetRequiredService<IContractMultipliers>(), provider.GetRequiredService<TimeProvider>())
                : null,
            () => provider.GetRequiredService<IGrainFactory>().GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk).DescribeHoldingsAsync(),
            provider.GetRequiredService<IOptionExpirySchedule>(),
            provider.GetRequiredService<QuotingMetrics>(),
            provider.GetRequiredService<TimeProvider>(),
            provider.GetRequiredService<ILogger<DeskExposureReconciliation>>()));
        services.TryAddKeyedSingleton<TimeProvider>(MarketClock.Key, (provider, _) => provider.GetRequiredService<TimeProvider>());
        return services;
    }
}
