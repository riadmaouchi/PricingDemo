using Pricing.Contracts;
using Quoting.Entities;

namespace Quoting.Grains;

public sealed record HedgeFill(decimal Price, string Venue, DateTimeOffset ExecutedAt);

public interface IHedgeVenue
{
    string VenueName { get; }

    Task<HedgeFill?> ExecuteAsync(string underlyingSymbol, HedgeSide side, decimal units);

    Task<decimal> FillRestingAsync(string underlyingSymbol, RestingSlice slice, DateTimeOffset from, DateTimeOffset before);
}

public sealed class SimulatedHedgeVenue(IGrainFactory grains, TimeProvider timeProvider) : IHedgeVenue
{
    public const string Name = "simulated";

    public string VenueName => Name;

    public async Task<HedgeFill?> ExecuteAsync(string underlyingSymbol, HedgeSide side, decimal units) =>
        await grains.GetGrain<IUnderlyingGrain>(underlyingSymbol.Trim().ToUpperInvariant()).DescribeCompositeSpotAsync() is { Price: var price } && double.IsFinite(price) && price > 0
            ? new HedgeFill(decimal.Round((decimal)price, 8), Name, timeProvider.GetUtcNow())
            : null;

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
