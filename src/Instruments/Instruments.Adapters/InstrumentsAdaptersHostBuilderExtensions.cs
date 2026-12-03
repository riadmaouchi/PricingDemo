using Instruments.Adapters.Catalogs;
using Instruments.Adapters.Notifications;
using Instruments.Adapters.Persistence;
using Instruments.Contracts;
using Instruments.UseCases;
using Messaging;
using Messaging.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Instruments.Adapters;

public static class InstrumentsAdaptersHostBuilderExtensions
{
    public const string DatabaseConnectionName = "instruments-db";

    public static IHostApplicationBuilder AddInstrumentsAdapters(this IHostApplicationBuilder builder)
    {
        builder.AddNpgsqlDbContext<InstrumentsDbContext>(
            DatabaseConnectionName,
            configureDbContextOptions: options => options.UseNpgsql(InstrumentsDatabaseSchema.ConfigureNpgsql));
        builder.Services.AddScoped<EntityFrameworkOptionContractRepository>();
        builder.Services.AddScoped<IOptionContractRepository>(provider => provider.GetRequiredService<EntityFrameworkOptionContractRepository>());
        builder.Services.AddScoped<IInstrumentsUnitOfWork>(provider => provider.GetRequiredService<EntityFrameworkOptionContractRepository>());
        builder.Services.AddScoped<IOptionContractListingNotifier, OutboxOptionContractListingNotifier>();
        builder.Services.AddMessageContracts(InstrumentsMessagesJsonContext.Default);
        builder.Services.AddEntityFrameworkOutbox<InstrumentsDbContext>();
        builder.Services.Configure<OptionCatalogUnderlyings>(builder.Configuration.GetSection("Catalogs"));
        builder.Services.AddHttpClient<DeribitOptionChainCatalog>(client => client.BaseAddress = DeribitOptionChainCatalog.BaseAddress);
        builder.Services.AddHttpClient<OkxOptionChainCatalog>(client => client.BaseAddress = OkxOptionChainCatalog.BaseAddress);
        builder.Services.AddHttpClient<BybitOptionChainCatalog>(client => client.BaseAddress = BybitOptionChainCatalog.BaseAddress);
        builder.Services.AddHttpClient<BinanceOptionChainCatalog>(client => client.BaseAddress = BinanceOptionChainCatalog.BaseAddress);
        builder.Services.AddTransient<IOptionChainCatalog>(provider => new VenueCatalogOutageTranslator(provider.GetRequiredService<DeribitOptionChainCatalog>()));
        builder.Services.AddTransient<IOptionChainCatalog>(provider => new VenueCatalogOutageTranslator(provider.GetRequiredService<OkxOptionChainCatalog>()));
        builder.Services.AddTransient<IOptionChainCatalog>(provider => new VenueCatalogOutageTranslator(provider.GetRequiredService<BybitOptionChainCatalog>()));
        builder.Services.AddTransient<IOptionChainCatalog>(provider => new VenueCatalogOutageTranslator(provider.GetRequiredService<BinanceOptionChainCatalog>()));
        return builder;
    }
}
