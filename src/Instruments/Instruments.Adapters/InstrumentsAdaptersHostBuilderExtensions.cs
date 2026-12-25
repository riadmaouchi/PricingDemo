using Instruments.Adapters.Catalogs;
using Instruments.Adapters.Notifications;
using Instruments.Adapters.Persistence;
using Instruments.Contracts;
using Instruments.UseCases;
using Messaging;
using Messaging.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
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
        builder.Services.AddOptionChainCatalogs(builder.Configuration);
        return builder;
    }

    public static IServiceCollection AddOptionChainCatalogs(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<OptionCatalogUnderlyings>(configuration.GetSection("Catalogs"));
        services.Configure<SimulatedOptionCatalogOptions>(configuration.GetSection(SimulatedOptionCatalogOptions.SectionName));
        if (bool.TryParse(configuration[$"{SimulatedOptionCatalogOptions.SectionName}:Enabled"], out var isSimulated) && isSimulated)
        {
            services.AddTransient<IOptionChainCatalog, SimulatedOptionChainCatalog>();
            return services;
        }

        services.AddHttpClient<DeribitOptionChainCatalog>(client => client.BaseAddress = DeribitOptionChainCatalog.BaseAddress);
        services.AddHttpClient<OkxOptionChainCatalog>(client => client.BaseAddress = OkxOptionChainCatalog.BaseAddress);
        services.AddHttpClient<BybitOptionChainCatalog>(client => client.BaseAddress = BybitOptionChainCatalog.BaseAddress);
        services.AddHttpClient<BinanceOptionChainCatalog>(client => client.BaseAddress = BinanceOptionChainCatalog.BaseAddress);
        services.AddTransient<IOptionChainCatalog>(provider => new VenueCatalogOutageTranslator(provider.GetRequiredService<DeribitOptionChainCatalog>()));
        services.AddTransient<IOptionChainCatalog>(provider => new VenueCatalogOutageTranslator(provider.GetRequiredService<OkxOptionChainCatalog>()));
        services.AddTransient<IOptionChainCatalog>(provider => new VenueCatalogOutageTranslator(provider.GetRequiredService<BybitOptionChainCatalog>()));
        services.AddTransient<IOptionChainCatalog>(provider => new VenueCatalogOutageTranslator(provider.GetRequiredService<BinanceOptionChainCatalog>()));
        services.AddAlpacaCatalog(configuration.GetSection(AlpacaCatalogOptions.SectionName));
        return services;
    }

    private static void AddAlpacaCatalog(this IServiceCollection services, IConfigurationSection section)
    {
        if (section.Get<AlpacaCatalogOptions>() is not { HasKey: true } alpaca)
        {
            return;
        }

        services.Configure<AlpacaCatalogOptions>(section);
        services.AddHttpClient<AlpacaOptionChainCatalog>(client =>
        {
            client.BaseAddress = alpaca.BaseAddress;
            client.DefaultRequestHeaders.Add("APCA-API-KEY-ID", alpaca.ApiKeyId);
            client.DefaultRequestHeaders.Add("APCA-API-SECRET-KEY", alpaca.ApiSecretKey);
        }).RedactLoggedHeaders(["APCA-API-KEY-ID", "APCA-API-SECRET-KEY"]);
        services.AddTransient<IOptionChainCatalog>(provider => new VenueCatalogOutageTranslator(provider.GetRequiredService<AlpacaOptionChainCatalog>()));
    }
}
