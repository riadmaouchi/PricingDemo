using Quoting.Entities;
using Quoting.UseCases;

namespace Quoting.Grains;

public sealed class SimulatedOrderEntry(DollarOrderBooks books) : IVenueOrderEntry
{
    public const string VenueUnavailable = "VenueUnavailable";

    public const string PriceGone = "PriceGone";

    public async Task<ChildOrderReport?> SendAsync(string underlyingSymbol, HedgeSide side, ChildOrder order)
    {
        var read = await books.ReadAsync(underlyingSymbol, order.Venue);
        if (read.FirstOrDefault(candidate => candidate.Venue == order.Venue) is not { } book)
        {
            return new ChildOrderReport(0m, 0m, VenueUnavailable);
        }

        var fill = HedgeRoute.CheapestFor(side, order.Units, [book], order.LimitPrice);
        return fill.AveragePrice is { } price ? new ChildOrderReport(fill.Units, price) : new ChildOrderReport(0m, 0m, PriceGone);
    }

    public Task<ChildOrderReport?> FindAsync(string underlyingSymbol, ChildOrder order) =>
        Task.FromResult<ChildOrderReport?>(new ChildOrderReport(0m, 0m, VenueUnavailable));
}
