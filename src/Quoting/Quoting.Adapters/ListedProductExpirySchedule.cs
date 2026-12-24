using Instruments.Contracts.Products;
using Quoting.UseCases;

namespace Quoting.Adapters;

public sealed class ListedProductExpirySchedule : IOptionExpirySchedule
{
    public DateTimeOffset ExpiresAt(string underlyingSymbol, DateOnly expiryDate) => OptionProducts.Of(underlyingSymbol).ExpiresAt(expiryDate);
}
