using System.Globalization;
using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;
using Pricing.Contracts;

namespace Gateway.OptionChainStreaming;

[Authorize]
public class ClientOptionChainHub(
    OptionChainFeeds feeds,
    IUnderlyingVenues venues,
    TimeProvider timeProvider,
    TraderStreamingMetrics metrics,
    IOptions<ClientSiteOptions> clientSite) : Hub
{
    public const string Path = "/hubs/option-chains";
    private static readonly TimeSpan SnapshotRefreshInterval = TimeSpan.FromSeconds(30);

    protected virtual bool SeesDeskPricing => false;

    protected IUnderlyingVenues Venues => venues;

    public async IAsyncEnumerable<TraderBoardMessage> StreamTheoreticalValues(
        string underlyingSymbol,
        string expiryDate,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var parsedExpiryDate = ExpiryOf(expiryDate);
        var differ = new TraderBoardDiffer(timeProvider, SnapshotRefreshInterval);
        var seesDeskPricing = SeesDeskPricing;
        var clientView = new ClientBoardView(clientSite.Value.ShowsVenueQuotes);
        metrics.RecordStreamOpened();
        try
        {
            await foreach (var board in feeds.SubscribeAsync(OptionChainGrainKey.For(underlyingSymbol, parsedExpiryDate), cancellationToken))
            {
                var message = differ.DescribeForTrader(seesDeskPricing ? board : clientView.ForClients(board));
                metrics.RecordMessageSent(message);
                yield return message;
            }
        }
        finally
        {
            metrics.RecordStreamClosed();
        }
    }

    public async Task<VenueHealthMessage[]> DescribeVenues(string underlyingSymbol) =>
        SeesDeskPricing || clientSite.Value.ShowsVenueQuotes
            ? [.. (await venues.DescribeAsync(underlyingSymbol)).Select(VenueHealthMessage.Of)]
            : [];

    public async Task<SpotHistoryMessage> DescribeSpotHistory(string underlyingSymbol) =>
        SpotHistoryMessage.Of(await venues.DescribeSpotHistoryAsync(underlyingSymbol));

    public async Task<AtTheMoneyTermPointMessage[]> DescribeAtTheMoneyTermStructure(string underlyingSymbol) =>
        AtTheMoneyTermPointMessage.Of(await venues.DescribeVolatilitySurfaceAsync(underlyingSymbol));

    protected static DateOnly ExpiryOf(string expiryDate) =>
        DateOnly.TryParseExact(expiryDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedExpiryDate)
            ? parsedExpiryDate
            : throw new HubException("Expiry date must be formatted as yyyy-MM-dd.");
}
