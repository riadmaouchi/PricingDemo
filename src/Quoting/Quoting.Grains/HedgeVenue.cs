using Pricing.Contracts;
using Quoting.Contracts;
using Quoting.Entities;

namespace Quoting.Grains;

public sealed record HedgeExecution(HedgeFill? Fill, bool IsAwaited = false);

public sealed record HedgeFill(decimal Units, decimal Price, string Venue, DateTimeOffset ExecutedAt, decimal Fees = 0m, IReadOnlyList<VenueShare>? Shares = null);

public interface IHedgeVenue
{
    string VenueName { get; }

    Task<HedgeExecution> ExecuteAsync(Guid hedgeId, string underlyingSymbol, HedgeSide side, decimal units, decimal? limitPrice = null);

    Task ForgetAsync(Guid hedgeId);

    Task<decimal> FillRestingAsync(string underlyingSymbol, RestingSlice slice, DateTimeOffset from, DateTimeOffset before);
}

public sealed class SimulatedHedgeVenue(IGrainFactory grains) : IHedgeVenue
{
    public const string Name = "simulated";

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
        routed.Shares?.Select(share => new VenueShare(share.Venue, share.Units, share.Price, share.Fees)).ToArray());

    public async Task<decimal> FillRestingAsync(string underlyingSymbol, RestingSlice slice, DateTimeOffset from, DateTimeOffset before)
    {
        var filledBefore = slice.Filled;
        var seconds = await grains.GetGrain<IUnderlyingGrain>(underlyingSymbol.Trim().ToUpperInvariant()).DescribeTradedVolumeAsync(from);
        foreach (var second in seconds.Where(second => second.StartsAt < before))
        {
            var furthestPrice = slice.Side == HedgeSide.Buy ? second.Low : second.High;
            slice.MatchAgainst(new VenueTrade(second.StartsAt, decimal.Round((decimal)furthestPrice, 8), decimal.Round((decimal)second.Volume, 8)));
        }

        return slice.Filled - filledBefore;
    }
}
