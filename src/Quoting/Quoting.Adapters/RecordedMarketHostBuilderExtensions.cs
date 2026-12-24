using Duende.AccessTokenManagement;
using InternalServices;
using MarketHistory.Contracts.Grpc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Quoting.UseCases;

namespace Quoting.Adapters;

public static class RecordedMarketHostBuilderExtensions
{
    private static readonly ClientCredentialsClientName ServiceClientName = ClientCredentialsClientName.Parse("quoting-backtester");

    public static IHostApplicationBuilder AddRecordedMarket(this IHostApplicationBuilder builder)
    {
        var addresses = builder.Configuration.GetSection(InternalServiceAddresses.ConfigurationSectionName).Get<InternalServiceAddresses>() ?? new InternalServiceAddresses();
        if (addresses.MarketHistoryGrpc is { } marketHistory)
        {
            builder.AddServiceAuthentication(ServiceClientName, "market-history.read");
            builder.Services.AddInternalServiceClient(marketHistory, ServiceClientName, callInvoker => new MarketHistoryService.MarketHistoryServiceClient(callInvoker));
        }

        builder.Services.AddTransient<IRecordedMarket>(provider => new RecordedMarketBenchmarks(
            provider.GetService<MarketHistoryService.MarketHistoryServiceClient>(),
            provider.GetRequiredService<ILogger<RecordedMarketBenchmarks>>()));
        return builder;
    }
}
