using System.Globalization;
using System.Runtime.CompilerServices;
using Gateway.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Pricing.Contracts;

namespace Gateway.OptionChainStreaming;

[Authorize]
public sealed class OptionChainHub(
    OptionChainFeeds feeds,
    IUnderlyingVenues venues,
    IChainPricingInputs pricingInputs,
    IDeskVolatilityMarks deskMarks,
    TimeProvider timeProvider,
    TraderStreamingMetrics metrics) : Hub
{
    public const string Path = "/hubs/option-chains";
    private static readonly TimeSpan SnapshotRefreshInterval = TimeSpan.FromSeconds(30);

    public async IAsyncEnumerable<TraderBoardMessage> StreamTheoreticalValues(
        string underlyingSymbol,
        string expiryDate,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        if (!DateOnly.TryParseExact(expiryDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedExpiryDate))
        {
            throw new HubException("Expiry date must be formatted as yyyy-MM-dd.");
        }

        var differ = new TraderBoardDiffer(timeProvider, SnapshotRefreshInterval);
        var seesDeskPricing = Context.User?.HasClaim(DeskRoles.ClaimType, DeskRoles.Trader) is true;
        var clientView = new ClientBoardView();
        metrics.RecordStreamOpened();
        try
        {
            await foreach (var board in feeds.SubscribeAsync(OptionChainGrainKey.For(underlyingSymbol, parsedExpiryDate), cancellationToken))
            {
                var message = differ.DescribeForTrader(seesDeskPricing ? board : clientView.WithoutDeskPricing(board));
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
        [.. (await venues.DescribeAsync(underlyingSymbol)).Select(VenueHealthMessage.Of)];

    [Authorize(Policy = DeskRoles.TraderPolicy)]
    public async Task<DeskVolatilityMarksMessage> DescribeDeskVolatilityMarks(string underlyingSymbol, string expiryDate) =>
        DeskVolatilityMarksMessage.Of(await deskMarks.DescribeAsync(underlyingSymbol, ExpiryOf(expiryDate)));

    [Authorize(Policy = DeskRoles.TraderPolicy)]
    public async Task<DeskVolatilityMarksChangeMessage> ChangeDeskVolatilityMarks(
        string underlyingSymbol,
        string expiryDate,
        double atTheMoneyShift,
        double skewShift,
        long expectedVersion,
        string? reason) =>
        DeskVolatilityMarksChangeMessage.Of(await deskMarks.ChangeAsync(underlyingSymbol, ExpiryOf(expiryDate), atTheMoneyShift, skewShift, expectedVersion, ChangedBy, reason));

    private string ChangedBy =>
        Context.User?.FindFirst("preferred_username")?.Value is { Length: > 0 } username ? username : Context.UserIdentifier ?? "desk";

    private static DateOnly ExpiryOf(string expiryDate) =>
        DateOnly.TryParseExact(expiryDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedExpiryDate)
            ? parsedExpiryDate
            : throw new HubException("Expiry date must be formatted as yyyy-MM-dd.");

    public async Task<PricingInputsMessage?> DescribePricingInputs(string underlyingSymbol, string expiryDate)
    {
        var parsedExpiryDate = ExpiryOf(expiryDate);
        return await pricingInputs.DescribeAsync(underlyingSymbol, parsedExpiryDate) is { } reading ? PricingInputsMessage.Of(reading) : null;
    }
}
