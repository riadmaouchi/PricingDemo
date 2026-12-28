using Microsoft.Extensions.Options;
using Pricing.Contracts;
using Quoting.Adapters.OrderBooks;
using Quoting.Contracts;
using Quoting.Entities;

namespace Quoting.Grains;

public sealed record HedgeExecution(HedgeFill? Fill, bool IsAwaited = false);

public sealed record HedgeFill(decimal Units, decimal Price, string Venue, DateTimeOffset ExecutedAt, decimal Fees = 0m, IReadOnlyList<VenueShare>? Shares = null, HedgeRoutingLine? Routing = null);

public interface IHedgeVenue
{
    string VenueName { get; }

    Task<HedgeExecution> ExecuteAsync(Guid hedgeId, string underlyingSymbol, HedgeSide side, decimal units, decimal? limitPrice = null);

    Task ForgetAsync(Guid hedgeId);

    Task<RestingFills> FillRestingAsync(string underlyingSymbol, RestingSlice slice, DateTimeOffset from, DateTimeOffset before);
}

public sealed class SimulatedHedgeVenue(IGrainFactory grains, IOptions<HedgeOrderBooksOptions> orderBooks) : IHedgeVenue
{
    public const string Name = "simulated";

    public static readonly TimeSpan ActivityLookBack = TimeSpan.FromMinutes(15);

    public string VenueName => Name;

    public async Task<HedgeExecution> ExecuteAsync(Guid hedgeId, string underlyingSymbol, HedgeSide side, decimal units, decimal? limitPrice = null)
    {
        var routed = await grains.GetGrain<IHedgeRouteGrain>(hedgeId).ExecuteAsync(new HedgeRouteTerms(underlyingSymbol.Trim().ToUpperInvariant(), side.ToString(), units, limitPrice));
        return new HedgeExecution(routed.IsAwaited || routed.Units <= 0m ? null : FillOf(routed), routed.IsAwaited);
    }

    public Task ForgetAsync(Guid hedgeId) => grains.GetGrain<IHedgeRouteGrain>(hedgeId).ForgetAsync();

    private static HedgeFill FillOf(HedgeRouteOutcome routed) => new(
        routed.Units,
        routed.Price,
        routed.Shares is { } shares ? string.Join(" + ", shares.Select(share => share.Venue)) : Name,
        routed.ExecutedAt,
        routed.Fees,
        routed.Shares?.Select(QuoteStreamMapping.ToShare).ToArray(),
        routed.Routing);

    public async Task<RestingFills> FillRestingAsync(string underlyingSymbol, RestingSlice slice, DateTimeOffset from, DateTimeOffset before)
    {
        var seconds = await grains.GetGrain<IUnderlyingGrain>(underlyingSymbol.Trim().ToUpperInvariant()).DescribeTradedVolumeAsync(from - ActivityLookBack);
        return RestingSplit.Fill(slice, seconds.GroupBy(second => second.Venue).Select(venue => ActivityOf(venue.Key, venue, slice.Side, from, before)).OfType<VenueActivity>());
    }

    private VenueActivity? ActivityOf(string venue, IEnumerable<TradedSecondReading> seconds, HedgeSide side, DateTimeOffset from, DateTimeOffset before)
    {
        var fees = orderBooks.Value;
        if (!fees.Enabled)
        {
            return ActivityOf(venue, 0m, seconds, side, from, before);
        }

        return fees.MakerFees.FirstOrDefault(fee => string.Equals(fee.Key, venue, StringComparison.OrdinalIgnoreCase)) is { Key: { } known, Value: var makerFee }
            ? ActivityOf(known, makerFee, seconds, side, from, before)
            : null;
    }

    private static VenueActivity ActivityOf(string venue, decimal makerFee, IEnumerable<TradedSecondReading> seconds, HedgeSide side, DateTimeOffset from, DateTimeOffset before)
    {
        var known = seconds.ToLookup(second => second.StartsAt < from);
        return new VenueActivity(
            venue,
            makerFee,
            known[true].Sum(second => decimal.Round((decimal)second.Volume, 8)),
            [.. known[false].Where(second => second.StartsAt < before).Select(second => new VenueTrade(second.StartsAt, decimal.Round((decimal)(side == HedgeSide.Buy ? second.Low : second.High), 8), decimal.Round((decimal)second.Volume, 8)))]);
    }
}
