using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Pricing.Adapters.Catalogs;
using Pricing.Contracts;
using Pricing.Grains;
using Pricing.UseCases;

namespace Pricing.Adapters.Replay;

public static class RecordedChainReplayServiceCollectionExtensions
{
    public static IServiceCollection AddRecordedChainReplay(this IServiceCollection services)
    {
        services.AddOptions<PricingGrainOptions>().BindConfiguration(PricingGrainOptions.ConfigurationSectionName);
        services.AddSingleton(provider => RecordedChainReplay.CadenceOf(provider.GetRequiredService<IOptions<PricingGrainOptions>>().Value));
        services.AddSingleton<IOptionExpirySchedule, ListedProductExpirySchedule>();
        services.AddTransient<IPastOptionChainCatalog, GrpcListedOptionChainCatalog>();
        services.AddTransient<IUnderlyingPricingParametersCatalog, GrpcUnderlyingPricingParametersCatalog>();
        services.AddTransient<IRecordedChainMarkets, GrpcRecordedChainMarkets>();
        services.AddTransient<ReplayRecordedChain>();
        services.AddTransient<IRecordedChainReplay, RecordedChainReplay>();
        return services;
    }
}
