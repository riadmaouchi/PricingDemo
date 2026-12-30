using Microsoft.Extensions.Options;
using Pricing.Contracts;
using Quoting.Contracts;
using Quoting.Entities;

namespace Quoting.Grains;

public sealed class HedgeCostGrain(DollarOrderBooks orderBooks, IOptions<QuotingGrainOptions> options) : Grain, IHedgeCostGrain
{
    private static readonly HedgeCostView Unknown = new(null, null);

    public async Task<HedgeCostView> EstimateAsync(string side, decimal units, TimeSpan duration)
    {
        var underlyingSymbol = this.GetPrimaryKeyString();
        if (!Enum.TryParse<HedgeSide>(side, ignoreCase: false, out var hedgeSide)
            || units <= 0m
            || await GrainFactory.GetGrain<IUnderlyingGrain>(underlyingSymbol).DescribeCompositeSpotAsync() is not { Price: var price }
            || !double.IsFinite(price)
            || price <= 0)
        {
            return Unknown;
        }

        var spotPrice = decimal.Round((decimal)price, 8);
        VenueOrderBook[] books = [.. (await orderBooks.ReadAsync(underlyingSymbol)).Where(book => book.IsNear(spotPrice))];
        var slices = (int)Math.Ceiling(duration / options.Value.HedgeSliceInterval);
        var cost = HedgeCost.Of(hedgeSide, units, slices, books, spotPrice);
        return new HedgeCostView(Rounded(cost.AtOnce), Rounded(cost.OverTime));
    }

    private static decimal? Rounded(decimal? dollars) => dollars is { } known ? decimal.Round(known, 2) : null;
}
