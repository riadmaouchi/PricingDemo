using Quoting.UseCases;

namespace Pricing.Grains.Tests;

public sealed class ContractMultipliersForTests : IContractMultipliers
{
    public const string UnderlyingOfAHundredUnitsPerContract = "RFSHUNDREDUNITS";

    public decimal Of(string underlyingSymbol) => underlyingSymbol == UnderlyingOfAHundredUnitsPerContract ? 100m : 1m;
}
