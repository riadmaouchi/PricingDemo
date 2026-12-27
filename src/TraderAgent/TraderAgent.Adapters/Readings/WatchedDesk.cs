using System.Globalization;
using TraderAgent.Entities;
using TraderAgent.UseCases;

namespace TraderAgent.Adapters.Readings;

public sealed class WatchedDesk(DeskReadings readings, TraderAgentOptions options, TimeProvider timeProvider) : IWatchedDesk
{
    public async Task<DeskSight?> LookAsync(TraderFocus focus, CancellationToken cancellationToken)
    {
        var desk = readings.DescribeDeskAsync();
        var requests = readings.DescribeRequestsAsync(cancellationToken);
        var venues = Task.WhenAll(options.EffectiveWatchedUnderlyings.Select(SilentVenuesOfAsync));
        var marks = Task.WhenAll(options.EffectiveWatchedUnderlyings.Select(MarksAboutToEndOfAsync));
        var opportunities = Task.WhenAll(focus.Chains.Select(chain => OpportunitiesOfAsync(chain, focus.EdgeThresholdInTicks)));
        try
        {
            await Task.WhenAll(desk, requests, venues, marks, opportunities);
        }
        catch (ReadingUnavailableException)
        {
            return null;
        }

        return new DeskSight(
        [
            .. ExposuresNearTheirLimit(await desk),
            .. (await venues).SelectMany(silent => silent),
            .. (await requests).Where(request => request.Status == "Streaming").Select(OpenedRequest),
            .. (await marks).SelectMany(ending => ending),
            .. (await opportunities).SelectMany(offered => offered),
        ],
        [.. focus.Chains.Select(chain => chain.ToString())]);
    }

    private IEnumerable<DeskEvent> ExposuresNearTheirLimit(DeskReading desk)
    {
        foreach (var exposure in desk.Exposure.Where(exposure => IsNear(exposure.DollarDelta, desk.MaximumNetDollarDeltaPerUnderlying)))
        {
            yield return new DeskEvent(
                DeskEventKind.ExposureNearItsLimit,
                $"dollar-delta:{exposure.UnderlyingSymbol}",
                string.Create(CultureInfo.InvariantCulture, $"The net dollar delta of the desk on {exposure.UnderlyingSymbol} is {exposure.DollarDelta:N0}, for a limit of {desk.MaximumNetDollarDeltaPerUnderlying:N0}."));
        }

        if (IsNear(desk.NetVegaPerVolatilityPoint, desk.MaximumNetVegaPerVolatilityPoint))
        {
            yield return new DeskEvent(
                DeskEventKind.ExposureNearItsLimit,
                "vega",
                string.Create(CultureInfo.InvariantCulture, $"The net vega of the desk is {desk.NetVegaPerVolatilityPoint:N0} per volatility point, for a limit of {desk.MaximumNetVegaPerVolatilityPoint:N0}."));
        }
    }

    private bool IsNear(decimal held, decimal limit) => limit > 0 && decimal.Abs(held) >= limit * options.WatchedShareOfALimit;

    private async Task<IEnumerable<DeskEvent>> SilentVenuesOfAsync(string underlyingSymbol) =>
        (await readings.DescribeVenuesAsync(underlyingSymbol))
        .Where(venue => venue is { IsSpotFresh: false, SpotQuotedAt: not null })
        .Select(venue => new DeskEvent(
            DeskEventKind.VenueWentSilent,
            $"{underlyingSymbol}:{venue.Venue}",
            string.Create(CultureInfo.InvariantCulture, $"{venue.Venue} no longer sends a fresh {underlyingSymbol} spot, its last one is of {venue.SpotQuotedAt:yyyy-MM-ddTHH:mm:ssZ}.")));

    private async Task<IEnumerable<DeskEvent>> MarksAboutToEndOfAsync(string underlyingSymbol) =>
        (await readings.DescribeHeldMarksAsync(underlyingSymbol))
        .Where(held => held.BackToTheMarketAt - timeProvider.GetUtcNow() <= options.NoticeBeforeMarksEnd)
        .Select(held => new DeskEvent(
            DeskEventKind.DeskMarksAboutToEnd,
            string.Create(CultureInfo.InvariantCulture, $"{underlyingSymbol}:{held.ExpiryDate:yyyy-MM-dd}:{held.Version}"),
            string.Create(CultureInfo.InvariantCulture, $"The desk marks of {underlyingSymbol} {held.ExpiryDate:yyyy-MM-dd} ({held.AtTheMoneyShift:0.##} points at the money, {held.SkewShift:0.##} in skew) go back to the market at {held.BackToTheMarketAt:yyyy-MM-ddTHH:mm:ssZ} unless a trader sets them again.")));

    private async Task<IEnumerable<DeskEvent>> OpportunitiesOfAsync(FollowedChain chain, double edgeThresholdInTicks)
    {
        var opportunities = await readings.DescribeOpportunitiesAsync(chain.UnderlyingSymbol, chain.ExpiryDate, edgeThresholdInTicks);
        return
        [
            .. opportunities.CrossedMarkets.Take(1).Select(crossed => new DeskEvent(
                DeskEventKind.VenuesCrossed,
                chain.ToString(),
                string.Create(CultureInfo.InvariantCulture, $"Two venues cross on {chain.UnderlyingSymbol} {chain.ExpiryDate:yyyy-MM-dd} {crossed.Strike:0.########} {crossed.Right}: bought at {crossed.BuyPrice:0.########} on {crossed.BuyVenue} and sold at {crossed.SellPrice:0.########} on {crossed.SellVenue}, it leaves {crossed.NetInDollars:0.##} dollars per unit after fees."))),
            .. opportunities.Edges.Take(1).Select(edge => new DeskEvent(
                DeskEventKind.EdgeBeyondTheThreshold,
                chain.ToString(),
                string.Create(CultureInfo.InvariantCulture, $"The best edge on {chain.UnderlyingSymbol} {chain.ExpiryDate:yyyy-MM-dd} is to {(edge.IsToBuy ? "buy" : "sell")} the {edge.Strike:0.########} {edge.Right} at {edge.Price:0.########}, {edge.EdgeInTicks:0.#} ticks from the desk fair price of {edge.FairValue:0.####}; the trader asked to hear from {edgeThresholdInTicks:0.#} ticks."))),
        ];
    }

    private static DeskEvent OpenedRequest(RequestLine request) =>
        new(
            DeskEventKind.RequestOpened,
            request.RequestId.ToString(),
            string.Create(CultureInfo.InvariantCulture, $"A client opened the request {request.RequestId}: {request.Quantity:0.########} × {request.UnderlyingSymbol} {request.ExpiryDate:yyyy-MM-dd} {request.Strike:0.########} {request.Right}{(request.Strategy.Length == 0 ? "" : $" ({request.Strategy})")}."));
}
