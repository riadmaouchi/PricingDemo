using Instruments.Contracts.Products;
using RequestHistory.UseCases;

namespace RequestHistory.Adapters;

public sealed class ListedProductContractMultipliers : IContractMultipliers
{
    public decimal Of(string underlyingSymbol) => OptionProducts.Of(underlyingSymbol).ContractMultiplier;
}
