using Instruments.Contracts.Products;
using Positions.UseCases;

namespace Positions.Adapters.Settlement;

public sealed class ListedProductExpirySchedule : IOptionExpirySchedule
{
    public DateTimeOffset ExpiresAt(string underlyingSymbol, DateOnly expiryDate) => OptionProducts.Of(underlyingSymbol).ExpiresAt(expiryDate);
}
