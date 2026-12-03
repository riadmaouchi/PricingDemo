using Microsoft.Extensions.DependencyInjection;

namespace Instruments.UseCases;

public static class InstrumentsUseCasesServiceCollectionExtensions
{
    public static IServiceCollection AddInstrumentsUseCases(this IServiceCollection services)
    {
        services.AddScoped<ListOptionChain>();
        services.AddScoped<BrowseOptionContracts>();
        services.AddScoped<ReconcileOptionChains>();
        services.AddScoped<PurgeExpiredOptionChains>();
        return services;
    }
}
