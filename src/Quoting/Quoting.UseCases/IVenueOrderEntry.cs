using Quoting.Entities;

namespace Quoting.UseCases;

public interface IVenueOrderEntry
{
    Task<ChildOrderReport?> SendAsync(string underlyingSymbol, HedgeSide side, ChildOrder order);

    Task<ChildOrderReport?> FindAsync(string underlyingSymbol, ChildOrder order);
}
