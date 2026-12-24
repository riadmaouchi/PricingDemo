using MarketNews.Adapters.EconomicSources;
using MarketNews.Adapters.Persistence;
using MarketNews.Adapters.Refreshing;
using MarketNews.Adapters.VenueSources;
using MarketNews.UseCases;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace MarketNews.Adapters;

public static class MarketNewsAdaptersHostBuilderExtensions
{
    public const string DatabaseConnectionName = "market-news-db";

    public static IHostApplicationBuilder AddMarketNewsAdapters(this IHostApplicationBuilder builder)
    {
        builder.AddNpgsqlDbContext<MarketNewsDbContext>(
            DatabaseConnectionName,
            configureDbContextOptions: options => options.UseNpgsql(MarketNewsDatabaseSchema.ConfigureNpgsql));
        builder.Services.Configure<MarketNewsOptions>(builder.Configuration.GetSection(MarketNewsOptions.SectionName));
        builder.Services.AddScoped<IEconomicCalendarStore, EntityFrameworkEconomicCalendarStore>();
        builder.Services.AddScoped<IVenueAnnouncementStore, EntityFrameworkVenueAnnouncementStore>();
        builder.Services.AddNewsSources();
        builder.Services.AddHostedService<EconomicCalendarRefreshService>();
        builder.Services.AddHostedService<VenueAnnouncementsRefreshService>();
        return builder;
    }

    public static IServiceCollection AddNewsSources(this IServiceCollection services)
    {
        services.AddSource<IEconomicEventSource, FederalReserveMeetings>(FederalReserveMeetings.BaseAddress, (site, _) => new FederalReserveMeetings(site));
        services.AddSource<IEconomicEventSource, EconomicAnalysisReleases>(EconomicAnalysisReleases.BaseAddress, (site, _) => new EconomicAnalysisReleases(site));
        services.AddSource<IEconomicEventSource, LaborStatisticsReleases>(LaborStatisticsReleases.BaseAddress, (site, options) => new LaborStatisticsReleases(site, options.FredApiKey));
        services.AddSource<IVenueAnnouncementSource, DeribitAnnouncements>(DeribitAnnouncements.BaseAddress, (site, _) => new DeribitAnnouncements(site));
        services.AddSource<IVenueAnnouncementSource, OkxAnnouncements>(OkxAnnouncements.BaseAddress, (site, _) => new OkxAnnouncements(site));
        services.AddSource<IVenueAnnouncementSource, BybitAnnouncements>(BybitAnnouncements.BaseAddress, (site, _) => new BybitAnnouncements(site));
        return services;
    }

    private static void AddSource<TSource, TSite>(this IServiceCollection services, Uri address, Func<HttpClient, MarketNewsOptions, TSite> sourceOver)
        where TSource : class
        where TSite : class, TSource
    {
        services.AddHttpClient(typeof(TSite).Name, client => client.BaseAddress = address);
        services.AddTransient<TSource>(provider => sourceOver(
            provider.GetRequiredService<IHttpClientFactory>().CreateClient(typeof(TSite).Name),
            provider.GetRequiredService<IOptions<MarketNewsOptions>>().Value));
    }
}
