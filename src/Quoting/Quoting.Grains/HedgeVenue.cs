using Pricing.Contracts;
using Quoting.Entities;
using Quoting.UseCases;

namespace Quoting.Grains;

public sealed record HedgeFill(decimal Price, string Venue, DateTimeOffset ExecutedAt, HedgeRoute? Route = null);

public interface IHedgeVenue
{
    string VenueName { get; }

    Task<HedgeFill?> ExecuteAsync(string underlyingSymbol, HedgeSide side, decimal units, decimal? limitPrice = null);

    Task<decimal> FillRestingAsync(string underlyingSymbol, RestingSlice slice, DateTimeOffset from, DateTimeOffset before);
}

public sealed class SimulatedHedgeVenue(IGrainFactory grains, TimeProvider timeProvider, IVenueOrderBooks orderBooks) : IHedgeVenue
{
    public const string Name = "simulated";

    public string VenueName => Name;

    public async Task<HedgeFill?> ExecuteAsync(string underlyingSymbol, HedgeSide side, decimal units, decimal? limitPrice = null)
    {
        var underlying = underlyingSymbol.Trim().ToUpperInvariant();
        if (await grains.GetGrain<IUnderlyingGrain>(underlying).DescribeCompositeSpotAsync() is not { Price: var price } || !double.IsFinite(price) || price <= 0)
        {
            return null;
        }

        var spotPrice = decimal.Round((decimal)price, 8);
        VenueOrderBook[] books = [.. (await orderBooks.ReadAsync(underlying)).Where(book => book.IsNear(spotPrice))];
        return books.Length == 0
            ? new HedgeFill(spotPrice, Name, timeProvider.GetUtcNow())
            : FillOn(HedgeRoute.CheapestFor(side, units, books, limitPrice));
    }

    private HedgeFill? FillOn(HedgeRoute route) =>
        route is { UnitsWithoutDepth: 0m, AveragePrice: { } averagePrice }
            ? new HedgeFill(decimal.Round(averagePrice, 8), string.Join(" + ", route.Shares.Select(share => share.Venue)), timeProvider.GetUtcNow(), route)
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
