using Messaging;
using Messaging.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using PricingParameters.Adapters.MarketSources;
using PricingParameters.Adapters.Notifications;
using PricingParameters.Adapters.Persistence;
using PricingParameters.Contracts;
using PricingParameters.UseCases;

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
        builder.Services.AddEntityFrameworkOutbox<PricingParametersDbContext>();
        builder.Services.AddHttpClient<DeribitVolatilityIndexSource>(client => client.BaseAddress = DeribitVolatilityIndexSource.BaseAddress);
        builder.Services.AddHttpClient<BinanceRealizedVolatilitySource>(client => client.BaseAddress = BinanceRealizedVolatilitySource.BaseAddress);
        builder.Services.AddTransient<IImpliedVolatilityIndexSource, ImpliedOrRealizedVolatilitySource>();
        builder.Services.AddHttpClient<IRiskFreeRateSource, FredTreasuryBillRateSource>(client => client.BaseAddress = FredTreasuryBillRateSource.BaseAddress);
        return builder;
    }
}
