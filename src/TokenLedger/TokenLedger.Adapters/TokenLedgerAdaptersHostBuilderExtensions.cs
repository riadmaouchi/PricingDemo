using Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Quoting.Contracts;
using TokenLedger.Adapters.Persistence;
using TokenLedger.Adapters.Settlement;
using TokenLedger.UseCases;

namespace TokenLedger.Adapters;

public static class TokenLedgerAdaptersHostBuilderExtensions
{
    public const string DatabaseConnectionName = "token-ledger-db";
    public const string TokenLedgerConsumerGroup = "token-ledger";

    public static IHostApplicationBuilder AddTokenLedgerAdapters(this IHostApplicationBuilder builder)
    {
        builder.AddNpgsqlDbContext<TokenLedgerDbContext>(
            DatabaseConnectionName,
            configureDbContextOptions: options => options.UseNpgsql(TokenLedgerDatabaseSchema.ConfigureNpgsql));
        builder.Services.AddScoped<ITokenLedger, EntityFrameworkTokenLedger>();
        builder.Services.AddScoped<ITradeSettlements, EntityFrameworkTradeSettlements>();
        builder.Services.TryAddSingleton(TimeProvider.System);
        builder.Services.AddHostedService<AwaitingSettlementsService>();
        builder.Services.AddMessageContracts(QuotingMessagesJsonContext.Default);
        builder.Services.AddMessageHandler<TradeExecuted, TradeExecutedHandler>(
            new Subscription(QuotingTopics.TradesExecuted, TokenLedgerConsumerGroup, ConsumptionMode.Competing));
        return builder;
    }
}
