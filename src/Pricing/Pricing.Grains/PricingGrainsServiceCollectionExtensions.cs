using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Pricing.UseCases;

namespace Pricing.Grains;

public static class PricingGrainsServiceCollectionExtensions
{
    public static IServiceCollection AddPricingGrainServices(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<PricingGrainOptions>(configuration.GetSection(PricingGrainOptions.ConfigurationSectionName));
        services.TryAddSingleton(TimeProvider.System);
        services.AddTransient<OpenOptionChainPricingSheet>();
        services.AddMetrics();
        services.TryAddSingleton<PricingEngineMetrics>();
        return services;
    }
}
