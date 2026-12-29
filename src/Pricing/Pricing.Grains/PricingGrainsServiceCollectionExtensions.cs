using Messaging;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Pricing.Contracts;
using Pricing.UseCases;
using RequestHistory.Contracts;

namespace Pricing.Grains;

public static class PricingGrainsServiceCollectionExtensions
{
    public static IServiceCollection AddPricingGrainServices(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<PricingGrainOptions>(configuration.GetSection(PricingGrainOptions.ConfigurationSectionName));
        services.AddMessageContracts(DeskDecisionMessagesJsonContext.Default);
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddKeyedSingleton<TimeProvider>(MarketClock.Key, (provider, _) => provider.GetRequiredService<TimeProvider>());
        services.AddTransient<OpenOptionChainPricingSheet>();
        services.AddMetrics();
        services.TryAddSingleton<PricingEngineMetrics>();
        return services;
    }
}
