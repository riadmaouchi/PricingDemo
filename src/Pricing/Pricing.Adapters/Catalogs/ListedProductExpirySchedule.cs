using Instruments.Contracts.Products;
using Pricing.UseCases;

namespace Pricing.Adapters.Catalogs;

public sealed class ListedProductExpirySchedule : IOptionExpirySchedule
{
    public DateTimeOffset ExpiresAt(string underlyingSymbol, DateOnly expiryDate) => OptionProducts.Of(underlyingSymbol).ExpiresAt(expiryDate);
}
