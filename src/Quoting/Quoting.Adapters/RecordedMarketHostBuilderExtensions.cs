using Duende.AccessTokenManagement;
using InternalServices;
using MarketHistory.Contracts.Grpc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Pricing.Contracts;
using Quoting.UseCases;
using RequestHistory.Contracts.Grpc;

namespace Quoting.Adapters;

public static class RecordedMarketHostBuilderExtensions
{
    public static readonly ClientCredentialsClientName ServiceClientName = ClientCredentialsClientName.Parse("quoting-backtester");

    public static InternalServiceAddresses AddRecordedMarket(this IHostApplicationBuilder builder)
    {
        var addresses = builder.Configuration.GetSection(InternalServiceAddresses.ConfigurationSectionName).Get<InternalServiceAddresses>() ?? new InternalServiceAddresses();
        builder.Services.AddSingleton(addresses);
        if (addresses.MarketHistoryGrpc is { } marketHistory)
        {
            builder.AddServiceAuthentication(ServiceClientName, ScopesReaching(addresses));
            builder.Services.AddInternalServiceClient(marketHistory, ServiceClientName, callInvoker => new MarketHistoryService.MarketHistoryServiceClient(callInvoker));
        }

        if (CanReplayRequests(addresses))
        {
            builder.Services.AddInternalServiceClient(addresses.RequestHistoryGrpc!, ServiceClientName, callInvoker => new RequestHistoryService.RequestHistoryServiceClient(callInvoker));
        }

        builder.Services.AddTransient<IRecordedMarket>(provider => new RecordedMarketBenchmarks(
            provider.GetService<MarketHistoryService.MarketHistoryServiceClient>(),
            provider.GetRequiredService<ILogger<RecordedMarketBenchmarks>>()));
        builder.Services.AddTransient<IRecordedRequests>(provider => new RecordedRequestsOfTheHistory(
            provider.GetService<RequestHistoryService.RequestHistoryServiceClient>(),
            provider.GetRequiredService<ILogger<RecordedRequestsOfTheHistory>>()));
        builder.Services.AddTransient<IRecordedValuations>(provider => new RecordedValuationsOfTheReplay(
            provider.GetService<IRecordedChainReplay>(),
            provider.GetRequiredService<ILogger<RecordedValuationsOfTheReplay>>()));
        builder.Services.AddOptions<LiveQuotingOptions>().BindConfiguration(LiveQuotingOptions.ConfigurationSectionName);
        builder.Services.AddSingleton(provider => provider.GetRequiredService<IOptions<LiveQuotingOptions>>().Value.ToLiveQuoting());
        return addresses;
    }

    public static bool CanReplayRequests(InternalServiceAddresses addresses) => addresses is { MarketHistoryGrpc: not null, RequestHistoryGrpc: not null };

    public static string ScopesReaching(InternalServiceAddresses addresses) =>
        CanReplayRequests(addresses)
            ? "market-history.read request-history.read instruments.read pricing-parameters.read"
            : "market-history.read";
}
