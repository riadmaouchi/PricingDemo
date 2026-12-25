using Instruments.Contracts.Products;
using Quoting.UseCases;

namespace Quoting.Adapters;

public sealed class ListedProductContractMultipliers : IContractMultipliers
{
    public decimal Of(string underlyingSymbol) => OptionProducts.Of(underlyingSymbol).ContractMultiplier;
}
