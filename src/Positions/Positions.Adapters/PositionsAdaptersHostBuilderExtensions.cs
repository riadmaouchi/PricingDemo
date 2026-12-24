using Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Positions.Adapters.Persistence;
using Positions.Adapters.Settlement;
using Positions.UseCases;
using Quoting.Contracts;

namespace Positions.Adapters;

public static class PositionsAdaptersHostBuilderExtensions
{
    public const string DatabaseConnectionName = "positions-db";
    public const string PositionsConsumerGroup = "positions";

    public static IHostApplicationBuilder AddPositionsAdapters(this IHostApplicationBuilder builder)
    {
        builder.AddNpgsqlDbContext<PositionsDbContext>(
            DatabaseConnectionName,
            configureDbContextOptions: options => options.UseNpgsql(PositionsDatabaseSchema.ConfigureNpgsql));
        builder.Services.AddScoped<IPositionBook, EntityFrameworkPositionBook>();
        builder.Services.TryAddSingleton<PositionsMetrics>();
        builder.Services.AddSingleton<IOptionExpirySchedule, ListedProductExpirySchedule>();
        builder.Services.AddHttpClient<IDeliveryPrices, DeribitDeliveryPrices>(client => client.BaseAddress = DeribitDeliveryPrices.BaseAddress);
        builder.Services.AddHostedService<ExpirySettlementService>();
        builder.Services.AddMessageContracts(QuotingMessagesJsonContext.Default);
        builder.Services.AddMessageHandler<TradeExecuted, TradeExecutedHandler>(
            new Subscription(QuotingTopics.TradesExecuted, PositionsConsumerGroup, ConsumptionMode.Competing));
        return builder;
    }
}
