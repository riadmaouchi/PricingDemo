using InternalServices;
using MarketHistory.Contracts.Grpc;
using Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Positions.Adapters.History;
using Positions.Adapters.Persistence;
using Positions.Adapters.Reconciliation;
using Positions.Adapters.Settlement;
using Positions.UseCases;
using Quoting.Contracts;

namespace Positions.Adapters;

public static class PositionsAdaptersHostBuilderExtensions
{
    public const string DatabaseConnectionName = "positions-db";
    public const string PositionsConsumerGroup = "positions";

    public static IHostApplicationBuilder AddPositionsAdapters(this IHostApplicationBuilder builder, Func<IServiceProvider, string?> authorizationOfTheCaller)
    {
        builder.AddNpgsqlDbContext<PositionsDbContext>(
            DatabaseConnectionName,
            configureDbContextOptions: options => options.UseNpgsql(PositionsDatabaseSchema.ConfigureNpgsql));
        builder.Services.AddScoped<IPositionBook, EntityFrameworkPositionBook>();
        builder.Services.AddScoped<ISettledTrades, EntityFrameworkSettledTrades>();
        builder.Services.AddScoped<IBookedTrades, EntityFrameworkBookedTrades>();
        builder.Services.TryAddSingleton<PositionsMetrics>();
        builder.Services.AddSingleton<IOptionExpirySchedule, ListedProductExpirySchedule>();
        builder.Services.AddOptions<FredOptions>().BindConfiguration(FredOptions.SectionName);
        builder.Services.AddHttpClient<DeribitDeliveryPrices>(client => client.BaseAddress = DeribitDeliveryPrices.BaseAddress);
        builder.Services.AddHttpClient<FredIndexClosingPrices>(client => client.BaseAddress = FredIndexClosingPrices.BaseAddress);
        builder.Services.AddTransient<IDeliveryPrices, DeliveryPricesByProduct>();
        builder.Services.AddHostedService<ExpirySettlementService>();
        builder.Services.AddHostedService<BooksReconciliationService>();
        builder.Services.AddMessageContracts(QuotingMessagesJsonContext.Default);
        builder.Services.AddMessageHandler<TradeExecuted, TradeExecutedHandler>(
            new Subscription(QuotingTopics.TradesExecuted, PositionsConsumerGroup, ConsumptionMode.Competing));
        builder.Services.AddMessageHandler<QuoteRequestSettled, QuoteRequestSettledHandler>(
            new Subscription(QuotingTopics.RequestsSettled, PositionsConsumerGroup, ConsumptionMode.Competing));
        return builder.AddRecordedOptionPrices(authorizationOfTheCaller);
    }

    private static IHostApplicationBuilder AddRecordedOptionPrices(this IHostApplicationBuilder builder, Func<IServiceProvider, string?> authorizationOfTheCaller)
    {
        var addresses = builder.Configuration.GetSection(InternalServiceAddresses.ConfigurationSectionName).Get<InternalServiceAddresses>() ?? new InternalServiceAddresses();
        if (addresses.MarketHistoryGrpc is { } marketHistory)
        {
            builder.Services.AddInternalServiceClientForTheCaller(marketHistory, authorizationOfTheCaller, callInvoker => new MarketHistoryService.MarketHistoryServiceClient(callInvoker));
        }

        builder.Services.TryAddSingleton(TimeProvider.System);
        builder.Services.AddTransient<IRecordedOptionPrices>(provider => new OptionPricesOfTheMarketHistory(
            provider.GetService<MarketHistoryService.MarketHistoryServiceClient>(),
            addresses,
            provider.GetRequiredService<TimeProvider>(),
            provider.GetRequiredService<ILogger<OptionPricesOfTheMarketHistory>>()));
        return builder;
    }
}
