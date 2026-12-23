using MarketData.Contracts;
using MarketHistory.Adapters.MessageHandlers;
using MarketHistory.Adapters.Persistence;
using MarketHistory.UseCases;
using Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace MarketHistory.Adapters;

public static class MarketHistoryAdaptersHostBuilderExtensions
{
    public const string DatabaseConnectionName = "market-history-db";
    public const string RecorderConsumerGroup = "market-history";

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
        builder.Services.AddOptions<MarketHistoryRetentionOptions>()
            .BindConfiguration(MarketHistoryRetentionOptions.SectionName)
            .Validate(options => options.RetentionInDays >= 1, "MarketHistory:RetentionInDays keeps at least one day.")
            .ValidateOnStart();
        return builder;
    }

    public static async Task KeepTheConfiguredMarketHistoryAsync(this IServiceProvider services, CancellationToken cancellationToken = default)
    {
        await using var scope = services.CreateAsyncScope();
        var days = scope.ServiceProvider.GetRequiredService<IOptions<MarketHistoryRetentionOptions>>().Value.RetentionInDays;
        await MarketHistoryRetention.KeepDaysAsync(scope.ServiceProvider.GetRequiredService<MarketHistoryDbContext>(), days, cancellationToken);
    }

    public static IHostApplicationBuilder AddMarketRecording(this IHostApplicationBuilder builder)
    {
        builder.Services.AddMessagePackContracts(MarketDataMessagePack.Formatters);
        builder.Services.AddMessageHandler<VenueSpotTick, VenueSpotTickRecording>(
            new Subscription(MarketDataTopics.VenueSpotTicks, RecorderConsumerGroup, ConsumptionMode.Competing));
        builder.Services.AddMessageHandler<VenueTradedSecond, VenueTradedSecondRecording>(
            new Subscription(MarketDataTopics.VenueTradedVolume, RecorderConsumerGroup, ConsumptionMode.Competing));
        builder.Services.AddMessageHandler<OptionChainQuotesTick, OptionChainQuotesRecording>(
            new Subscription(MarketDataTopics.OptionChainQuotes, RecorderConsumerGroup, ConsumptionMode.Competing));
        return builder;
    }
}
