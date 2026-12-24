using MarketHistory.Contracts.Grpc;
using Messaging;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Pricing.Contracts;
using Quoting.Adapters;
using Quoting.Contracts;
using Quoting.UseCases;

namespace Quoting.Grains;

public static class QuotingGrainsServiceCollectionExtensions
{
    public static IServiceCollection AddQuotingGrainServices(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<QuotingGrainOptions>(configuration.GetSection(QuotingGrainOptions.ConfigurationSectionName));
        services.AddMessageContracts(QuotingMessagesJsonContext.Default);
        services.TryAddSingleton<IQuoteRequestJournalRetention, JournalsKeptForever>();
        services.TryAddSingleton<IOptionExpirySchedule, ListedProductExpirySchedule>();
        services.AddMetrics();
        services.TryAddSingleton<QuotingMetrics>();
        services.TryAddSingleton<IHedgeVenue>(provider => new SimulatedHedgeVenue(provider.GetRequiredService<IGrainFactory>(), provider.GetRequiredKeyedService<TimeProvider>(MarketClock.Key)));
        services.TryAddSingleton(provider => new RecordedMarketBenchmarks(
            provider.GetService<MarketHistoryService.MarketHistoryServiceClient>(),
            provider.GetRequiredService<ILogger<RecordedMarketBenchmarks>>()));
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddKeyedSingleton<TimeProvider>(MarketClock.Key, (provider, _) => provider.GetRequiredService<TimeProvider>());
        return services;
    }
}
