using Microsoft.Extensions.Options;
using Pricing.Contracts;
using Quoting.Adapters.OrderBooks;
using Quoting.Entities;
using Quoting.UseCases;

namespace Quoting.Grains;

public sealed class SimulatedVenueOrderBooks(IGrainFactory grains, IOptions<HedgeOrderBooksOptions> options) : IVenueOrderBooks
{
    public async Task<IReadOnlyList<VenueOrderBook>> ReadAsync(string underlyingSymbol, string? venue = null)
    {
        if (await grains.GetGrain<IUnderlyingGrain>(underlyingSymbol).DescribeCompositeSpotAsync() is not { Price: var price } || !double.IsFinite(price) || price <= 0)
        {
            return [];
        }

        var spotPrice = decimal.Round((decimal)price, 8);
        return
        [
            .. options.Value.TakerFees
                .Where(fee => venue is null || fee.Key == venue)
                .Select(fee => SimulatedMarketDepth.Around(spotPrice, fee.Key, fee.Value)),
        ];
    }
}
