using MarketHistory.Adapters.Persistence;
using MarketHistory.UseCases;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace MarketHistory.Adapters;

public static class MarketHistoryAdaptersHostBuilderExtensions
{
    public const string DatabaseConnectionName = "market-history-db";

    public static IHostApplicationBuilder AddMarketHistoryAdapters(this IHostApplicationBuilder builder)
    {
        builder.AddNpgsqlDbContext<MarketHistoryDbContext>(
            DatabaseConnectionName,
            configureDbContextOptions: options => options.UseNpgsql(MarketHistoryDatabaseSchema.ConfigureNpgsql));
        builder.Services.AddScoped<PostgresMarketRecorder>();
        builder.Services.AddScoped<IMarketRecorder>(services => services.GetRequiredService<PostgresMarketRecorder>());
        builder.Services.AddScoped<IMarketHistory>(services => services.GetRequiredService<PostgresMarketRecorder>());
        builder.Services.AddScoped<RecordMarket>();
        builder.Services.AddScoped<ReadMarketHistory>();
        return builder;
    }
}
