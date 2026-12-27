using System.Globalization;
using TraderAgent.Entities;
using TraderAgent.UseCases;

namespace TraderAgent.Adapters.Readings;

public sealed class WatchedDesk(DeskReadings readings, TraderAgentOptions options) : IWatchedDesk
{
    public async Task<DeskSight?> LookAsync(CancellationToken cancellationToken)
    {
        var desk = readings.DescribeDeskAsync();
        var requests = readings.DescribeRequestsAsync(cancellationToken);
        var venues = Task.WhenAll(options.EffectiveWatchedUnderlyings.Select(SilentVenuesOfAsync));
        try
        {
            await Task.WhenAll(desk, requests, venues);
        }
        catch (ReadingUnavailableException)
        {
            return null;
        }

        return new DeskSight([
            .. ExposuresNearTheirLimit(await desk),
            .. (await venues).SelectMany(silent => silent),
            .. (await requests).Where(request => request.Status == "Streaming").Select(OpenedRequest),
        ]);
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

    private static DeskEvent OpenedRequest(RequestLine request) =>
        new(
            DeskEventKind.RequestOpened,
            request.RequestId.ToString(),
            string.Create(CultureInfo.InvariantCulture, $"A client opened the request {request.RequestId}: {request.Quantity:0.########} × {request.UnderlyingSymbol} {request.ExpiryDate:yyyy-MM-dd} {request.Strike:0.########} {request.Right}{(request.Strategy.Length == 0 ? "" : $" ({request.Strategy})")}."));
}
