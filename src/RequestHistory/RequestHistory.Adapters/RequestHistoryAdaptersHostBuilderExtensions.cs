using Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Quoting.Contracts;
using RequestHistory.Adapters.Persistence;
using RequestHistory.Contracts;
using RequestHistory.UseCases;

namespace RequestHistory.Adapters;

public static class RequestHistoryAdaptersHostBuilderExtensions
{
    public const string DatabaseConnectionName = "request-history-db";
    public const string RequestHistoryConsumerGroup = "request-history";

    public static IHostApplicationBuilder AddRequestHistoryAdapters(this IHostApplicationBuilder builder)
    {
        builder.AddNpgsqlDbContext<RequestHistoryDbContext>(
            DatabaseConnectionName,
            configureDbContextOptions: options => options.UseNpgsql(RequestHistoryDatabaseSchema.ConfigureNpgsql));
        builder.Services.AddScoped<IRequestArchive, EntityFrameworkRequestArchive>();
        builder.Services.AddScoped<IDeskDecisionArchive, EntityFrameworkDeskDecisionArchive>();
        builder.Services.AddSingleton<IContractMultipliers, ListedProductContractMultipliers>();
        builder.Services.AddMessageContracts(QuotingMessagesJsonContext.Default);
        builder.Services.AddMessageHandler<QuoteRequestSettled, QuoteRequestSettledHandler>(
            new Subscription(QuotingTopics.RequestsSettled, RequestHistoryConsumerGroup, ConsumptionMode.Competing));
        builder.Services.AddMessageContracts(DeskDecisionMessagesJsonContext.Default);
        builder.Services.AddMessageHandler<DeskDecisionTaken, DeskDecisionTakenHandler>(
            new Subscription(DeskDecisionTopics.DecisionsTaken, RequestHistoryConsumerGroup, ConsumptionMode.Competing));
        return builder;
    }
}
