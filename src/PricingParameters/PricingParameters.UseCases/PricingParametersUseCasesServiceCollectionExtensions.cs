using Microsoft.Extensions.DependencyInjection;

namespace PricingParameters.UseCases;

public static class PricingParametersUseCasesServiceCollectionExtensions
{
    public static IServiceCollection AddPricingParametersUseCases(this IServiceCollection services)
    {
        services.AddScoped<SetUnderlyingPricingParameters>();
        services.AddScoped<HoldExpiryPricingParameters>();
        services.AddScoped<BrowseUnderlyingPricingParameters>();
        services.AddScoped<CalibrateUnderlyingPricingParameters>();
        services.AddScoped<ReadDailyMarkets>();
        return services;
    }
}
