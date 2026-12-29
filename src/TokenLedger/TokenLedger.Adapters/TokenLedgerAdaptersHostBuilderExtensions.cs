using Duende.AccessTokenManagement;
using InternalServices;
using Messaging;
using Messaging.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Positions.Contracts.Grpc;
using Quoting.Contracts;
using RequestHistory.Contracts;
using TokenLedger.Adapters.Network;
using TokenLedger.Adapters.Persistence;
using TokenLedger.Adapters.Settlement;
using TokenLedger.UseCases;

namespace TokenLedger.Adapters;

public static class TokenLedgerAdaptersHostBuilderExtensions
{
    public const string DatabaseConnectionName = "token-ledger-db";
    public const string TokenLedgerConsumerGroup = "token-ledger";

    private const string PositionsScope = "positions.read";

    private static readonly ClientCredentialsClientName ServiceClientName = ClientCredentialsClientName.Parse("token-ledger");

    public static IHostApplicationBuilder AddTokenLedgerAdapters(this IHostApplicationBuilder builder, bool readsTheDesk)
    {
        builder.AddNpgsqlDbContext<TokenLedgerDbContext>(
            DatabaseConnectionName,
            configureDbContextOptions: options => options.UseNpgsql(TokenLedgerDatabaseSchema.ConfigureNpgsql));
        builder.Services.AddScoped<ITokenLedger, EntityFrameworkTokenLedger>();
        builder.Services.AddScoped<IAccountFreezes, EntityFrameworkAccountFreezes>();
        builder.Services.AddMessageContracts(DeskDecisionMessagesJsonContext.Default);
        builder.Services.AddEntityFrameworkOutbox<TokenLedgerDbContext>();
        builder.Services.AddScoped<ITradeSettlements, EntityFrameworkTradeSettlements>();
        builder.Services.TryAddSingleton(TimeProvider.System);
        builder.Services.AddHostedService<AwaitingSettlementsService>();
        if (readsTheDesk)
        {
            builder.Services.AddSingleton<IReferencePeg, ReferencePegOfTheDesk>();
            builder.Services.AddSingleton<IOptionStress, OptionStressOfTheDesk>();
        }
        else
        {
            builder.Services.AddSingleton<IReferencePeg, NoReferencePeg>();
            builder.Services.AddSingleton<IOptionStress, NoOptionStress>();
        }

        builder.Services.AddSingleton<IOptionTerms, ListedOptionTerms>();
        builder.Services.AddScoped<IExpiredHoldings, EntityFrameworkExpiredHoldings>();
        builder.Services.AddScoped<IMarginCalls, EntityFrameworkMarginCalls>();
        builder.Services.AddHostedService<MarginCallsService>();

        builder.AddTokenNetwork();
        builder.AddReadingsOfThePositions();
        builder.Services.AddMessageContracts(QuotingMessagesJsonContext.Default);
        builder.Services.AddMessageHandler<TradeExecuted, TradeExecutedHandler>(
            new Subscription(QuotingTopics.TradesExecuted, TokenLedgerConsumerGroup, ConsumptionMode.Competing));
        return builder;
    }

    private static void AddTokenNetwork(this IHostApplicationBuilder builder)
    {
        builder.Services.AddScoped<IMovementsForTheNetwork, EntityFrameworkMovementsForTheNetwork>();
        var settings = builder.Configuration.GetSection(TokenNetworkOptions.SectionName);
        if (settings.Get<TokenNetworkOptions>()?.Address is null)
        {
            return;
        }

        builder.Services.AddOptions<TokenNetworkOptions>().Bind(settings).ValidateDataAnnotations().ValidateOnStart();
        builder.Services.AddHttpClient<ITokenNetwork, EthereumTokenNetwork>();
        builder.Services.AddScoped<RecordOnTheNetwork>();
        builder.Services.AddHostedService<NetworkRecordingService>();
    }

    private static void AddReadingsOfThePositions(this IHostApplicationBuilder builder)
    {
        var addresses = builder.Configuration.GetSection(InternalServiceAddresses.ConfigurationSectionName).Get<InternalServiceAddresses>() ?? new InternalServiceAddresses();
        if (addresses.PositionsGrpc is not { } positions)
        {
            return;
        }

        builder.Services.AddSingleton(addresses);
        builder.AddServiceAuthentication(ServiceClientName, PositionsScope);
        builder.Services.AddInternalServiceClient(positions, ServiceClientName, callInvoker => new DeliveryPriceService.DeliveryPriceServiceClient(callInvoker));
        builder.Services.AddTransient<IDeliveryPrices, DeliveryPricesOfThePositions>();
        builder.Services.AddScoped<SettleExpiredOptions>();
        builder.Services.AddHostedService<ExpiredOptionsService>();
        builder.Services.AddInternalServiceClient(positions, ServiceClientName, callInvoker => new DeskBookService.DeskBookServiceClient(callInvoker));
        builder.Services.AddTransient<ITradesOfTheBook, TradesOfThePositions>();
        builder.Services.TryAddSingleton<TokenLedgerMetrics>();
        builder.Services.AddScoped<ReconcileWithTheBook>();
        builder.Services.AddHostedService<LedgerReconciliationService>();
    }
}
