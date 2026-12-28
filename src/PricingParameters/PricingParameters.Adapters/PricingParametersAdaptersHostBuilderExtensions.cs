using Messaging;
using Messaging.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using PricingParameters.Adapters.MarketSources;
using PricingParameters.Adapters.Notifications;
using PricingParameters.Adapters.Persistence;
using PricingParameters.Contracts;
using PricingParameters.UseCases;
using RequestHistory.Contracts;

namespace PricingParameters.Adapters;

public static class PricingParametersAdaptersHostBuilderExtensions
{
    public const string DatabaseConnectionName = "pricing-parameters-db";

    public static IHostApplicationBuilder AddPricingParametersAdapters(this IHostApplicationBuilder builder)
    {
        builder.AddNpgsqlDbContext<PricingParametersDbContext>(
            DatabaseConnectionName,
            configureDbContextOptions: options => options.UseNpgsql(PricingParametersDatabaseSchema.ConfigureNpgsql));
        builder.Services.AddScoped<IUnderlyingPricingParametersRepository, EntityFrameworkUnderlyingPricingParametersRepository>();
        builder.Services.AddScoped<IPricingParametersChangeNotifier, OutboxPricingParametersChangeNotifier>();
        builder.Services.AddMessageContracts(PricingParametersMessagesJsonContext.Default);
        builder.Services.AddMessageContracts(DeskDecisionMessagesJsonContext.Default);
        builder.Services.AddEntityFrameworkOutbox<PricingParametersDbContext>();
        builder.Services.AddCalibrationSources(builder.Configuration);
        return builder;
    }

    public static IServiceCollection AddCalibrationSources(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<SimulatedMarketSourceOptions>(configuration.GetSection(SimulatedMarketSourceOptions.SectionName));
        if (bool.TryParse(configuration[$"{SimulatedMarketSourceOptions.SectionName}:Enabled"], out var isSimulated) && isSimulated)
        {
            services.AddTransient<IImpliedVolatilityIndexSource, SimulatedVolatilityIndexSource>();
            services.AddTransient<IRiskFreeRateSource, SimulatedRiskFreeRateSource>();
            services.AddTransient<IDailyMarketSource, SimulatedDailyMarketSource>();
            return services;
        }

        services.AddHttpClient<DeribitVolatilityIndexSource>(client => client.BaseAddress = DeribitVolatilityIndexSource.BaseAddress);
        services.AddHttpClient<IDailyMarketSource, DeribitDailyMarketSource>(client => client.BaseAddress = DeribitVolatilityIndexSource.BaseAddress);
        services.AddHttpClient<BinanceRealizedVolatilitySource>(client => client.BaseAddress = BinanceRealizedVolatilitySource.BaseAddress);
        services.Configure<FredOptions>(configuration.GetSection(FredOptions.SectionName));
        services.AddHttpClient<FredObservations>(client => client.BaseAddress = FredObservations.BaseAddress);
        services.AddTransient<IImpliedVolatilityIndexSource, ImpliedOrRealizedVolatilitySource>();
        services.AddHttpClient<IRiskFreeRateSource, FredTreasuryBillRateSource>(client => client.BaseAddress = FredTreasuryBillRateSource.BaseAddress);
        return services;
    }
}
