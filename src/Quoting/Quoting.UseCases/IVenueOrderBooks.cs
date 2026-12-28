using Quoting.Entities;

namespace Quoting.UseCases;

public interface IVenueOrderBooks
{
    Task<IReadOnlyList<VenueOrderBook>> ReadAsync(string underlyingSymbol, string? venue = null);
}
