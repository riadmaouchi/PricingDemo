using Gateway.Authentication;
using Gateway.PricingSheets;
using Gateway.QuoteRequests;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;

namespace Gateway.OptionChainStreaming;

[Authorize]
public sealed class OptionChainHub(
    OptionChainFeeds feeds,
    IUnderlyingVenues venues,
    IChainPricingInputs pricingInputs,
    IDeskVolatilityMarks deskMarks,
    PricingSheetValuation pricingSheets,
    TimeProvider timeProvider,
    TraderStreamingMetrics metrics,
    IOptions<ClientSiteOptions> clientSite) : ClientOptionChainHub(feeds, venues, timeProvider, metrics, clientSite)
{
    [Authorize(Policy = DeskRoles.TraderPolicy)]
    public Task<PricingSheetValueMessage[]> ValueSheetRows(PricingSheetRowMessage[] rows) =>
        pricingSheets.ValueAsync(rows, Context.ConnectionAborted);

    protected override bool SeesDeskPricing => Context.User?.HasClaim(DeskRoles.ClaimType, DeskRoles.Trader) is true;

    [Authorize(Policy = DeskRoles.TraderPolicy)]
    public async Task<VolatilityTermStructureMessage?> DescribeVolatilityTermStructure(string underlyingSymbol) =>
        VolatilityTermStructureMessage.Of(await Venues.DescribeVolatilitySurfaceAsync(underlyingSymbol));

    [Authorize(Policy = DeskRoles.TraderPolicy)]
    public async Task<StablecoinPegMessage[]> DescribeStablecoinPegs() =>
        [.. (await Venues.DescribeStablecoinPegsAsync()).Select(StablecoinPegMessage.Of)];

    [Authorize(Policy = DeskRoles.TraderPolicy)]
    public async Task<OptionRoutingMessage?> DescribeOptionRoute(string underlyingSymbol, string expiryDate, string optionId, bool isToBuy, string quantity)
    {
        if (!Guid.TryParse(optionId, out var routedOption) || !QuoteStreamMessages.TryParseAmount(quantity, out var routedQuantity) || routedQuantity <= 0m)
        {
            throw new HubException("An option and a positive quantity are needed to describe a route.");
        }

        var routing = await Venues.DescribeOptionRouteAsync(underlyingSymbol, ExpiryOf(expiryDate), routedOption, isToBuy, routedQuantity);
        return routing is null ? null : OptionRoutingMessage.Of(routing);
    }

    [Authorize(Policy = DeskRoles.TraderPolicy)]
    public async Task<DeskVolatilityMarksMessage> DescribeDeskVolatilityMarks(string underlyingSymbol, string expiryDate) =>
        DeskVolatilityMarksMessage.Of(await deskMarks.DescribeAsync(underlyingSymbol, ExpiryOf(expiryDate)));

    [Authorize(Policy = DeskRoles.TraderPolicy)]
    public async Task<HeldDeskMarksMessage[]> DescribeHeldDeskMarks(string underlyingSymbol) =>
        [.. (await deskMarks.DescribeHeldAsync(underlyingSymbol)).Select(held => HeldDeskMarksMessage.Of(underlyingSymbol, held))];

    [Authorize(Policy = DeskRoles.TraderPolicy)]
    public async Task<DeskVolatilityMarksChangeMessage> ChangeDeskVolatilityMarks(
        string underlyingSymbol,
        string expiryDate,
        double atTheMoneyShift,
        double skewShift,
        long expectedVersion,
        string? reason) =>
        DeskVolatilityMarksChangeMessage.Of(await deskMarks.ChangeAsync(underlyingSymbol, ExpiryOf(expiryDate), atTheMoneyShift, skewShift, expectedVersion, ChangedBy, reason));

    public async Task<PricingInputsMessage?> DescribePricingInputs(string underlyingSymbol, string expiryDate)
    {
        var parsedExpiryDate = ExpiryOf(expiryDate);
        return await pricingInputs.DescribeAsync(underlyingSymbol, parsedExpiryDate) is { } reading ? PricingInputsMessage.Of(reading) : null;
    }

    private string ChangedBy =>
        Context.User?.FindFirst("preferred_username")?.Value is { Length: > 0 } username ? username : Context.UserIdentifier ?? "desk";
}
