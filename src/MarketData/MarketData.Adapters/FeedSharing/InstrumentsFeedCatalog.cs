using Grpc.Core;
using Instruments.Contracts.Grpc;
using MarketData.Entities;
using MarketData.UseCases.FeedSharing;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MarketData.Adapters.FeedSharing;

public sealed partial class InstrumentsFeedCatalog(
    OptionChainCatalogService.OptionChainCatalogServiceClient instruments,
    IOptions<MarketDataUnderlyingsOptions> configuredUnderlyings,
    IOptions<FeedSharingOptions> sharingOptions,
    TimeProvider timeProvider,
    ILogger<InstrumentsFeedCatalog> logger) : IInstrumentFeedCatalog
{
    private IReadOnlyList<ListedInstrumentFeed>? listed;
    private DateTimeOffset nextRefreshAt = DateTimeOffset.MinValue;

    public async Task<IReadOnlyList<ListedInstrumentFeed>> ListAsync(CancellationToken cancellationToken)
    {
        if (listed is not null && timeProvider.GetUtcNow() < nextRefreshAt)
        {
            return listed;
        }

        var options = sharingOptions.Value;
        nextRefreshAt = timeProvider.GetUtcNow() + options.CatalogRefreshInterval;
        try
        {
            var traded = await instruments.ListTradedExpiriesAsync(new ListTradedExpiriesRequest(), deadline: timeProvider.GetUtcNow().UtcDateTime + options.CatalogDeadline, cancellationToken: cancellationToken);
            var refreshed = InstrumentFeedSplitting.FeedsOf(
                traded.Expiries.Select(expiry => new ListedExpiry(expiry.UnderlyingSymbol, expiry.ExpiryDate.ToDateOnly(), expiry.TradedContracts)),
                options.LargestUnsplitUnderlying);
            if (refreshed.Count > 0 && (listed is null || !listed.SequenceEqual(refreshed)))
            {
                listed = refreshed;
                LogCatalogued(refreshed.Count);
            }
        }
        catch (RpcException exception)
        {
            LogInstrumentsUnavailable(exception);
        }

        return listed ??= [.. configuredUnderlyings.Value.EffectiveSymbols.Select(symbol => new ListedInstrumentFeed(new InstrumentFeed(symbol), 0))];
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Instrument catalogue refreshed: {FeedCount} feeds to share")]
    private partial void LogCatalogued(int feedCount);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The instruments service did not list the traded expiries; the feeds known so far are kept")]
    private partial void LogInstrumentsUnavailable(Exception exception);
}
