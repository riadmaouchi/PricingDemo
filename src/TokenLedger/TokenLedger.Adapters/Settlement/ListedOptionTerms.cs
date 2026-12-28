using Instruments.Contracts.Products;
using TokenLedger.UseCases;

namespace TokenLedger.Adapters.Settlement;

public sealed class ListedOptionTerms : IOptionTerms
{
    public DateTimeOffset ExpiresAt(Expiry expiry) => OptionProducts.Of(expiry.UnderlyingSymbol).ExpiresAt(expiry.Date);

    public decimal UnitsPerContract(string underlyingSymbol) => OptionProducts.Of(underlyingSymbol).ContractMultiplier;
}
