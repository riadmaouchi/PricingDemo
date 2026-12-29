using Microsoft.Extensions.DependencyInjection;

namespace Positions.UseCases;

public static class PositionsUseCasesServiceCollectionExtensions
{
    public static IServiceCollection AddPositionsUseCases(this IServiceCollection services) =>
        services.AddScoped<BookExecutedTrade>().AddScoped<BrowsePositions>().AddScoped<SettleExpiredPositions>().AddScoped<ReadDeliveryPrice>().AddScoped<MeasureDeskResult>().AddScoped<ReconcileTheBooks>().AddScoped<ReadBookedTrades>();
}
