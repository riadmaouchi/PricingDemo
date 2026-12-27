using MarketHistory.Contracts.Grpc;
using MarketNews.Contracts.Grpc;
using Messaging;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Pricing.Contracts;
using PricingParameters.Contracts.Grpc;
using Quoting.Adapters;
using Quoting.Contracts;
using Quoting.UseCases;

namespace Quoting.Grains;

public static class QuotingGrainsServiceCollectionExtensions
{
    public static IServiceCollection AddQuotingGrainServices(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<QuotingGrainOptions>()
            .Bind(configuration.GetSection(QuotingGrainOptions.ConfigurationSectionName))
            .Validate(options => options.EventWindow.IsValid, "Prices widen at most two hours before and two hours after an economic event.");
        services.AddMessageContracts(QuotingMessagesJsonContext.Default);
        services.TryAddSingleton<IQuoteRequestJournalRetention, JournalsKeptForever>();
        services.TryAddSingleton<IOptionExpirySchedule, ListedProductExpirySchedule>();
        services.TryAddSingleton<IContractMultipliers, ListedProductContractMultipliers>();
        services.AddMetrics();
        services.TryAddSingleton<QuotingMetrics>();
        services.TryAddSingleton<IHedgeVenue>(provider => new SimulatedHedgeVenue(provider.GetRequiredService<IGrainFactory>(), provider.GetRequiredKeyedService<TimeProvider>(MarketClock.Key)));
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
        services.TryAddKeyedSingleton<TimeProvider>(MarketClock.Key, (provider, _) => provider.GetRequiredService<TimeProvider>());
        return services;
    }
}
