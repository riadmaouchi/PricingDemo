using Microsoft.Extensions.DependencyInjection;

namespace MarketNews.UseCases;

public static class MarketNewsUseCasesServiceCollectionExtensions
{
    public static IServiceCollection AddMarketNewsUseCases(this IServiceCollection services) =>
        services.AddScoped<RefreshEconomicCalendar>().AddScoped<ReadEconomicCalendar>().AddScoped<RefreshVenueAnnouncements>().AddScoped<ReadVenueNews>();
}
