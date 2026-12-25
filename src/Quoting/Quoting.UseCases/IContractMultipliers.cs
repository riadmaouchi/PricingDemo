namespace Quoting.UseCases;

public interface IContractMultipliers
{
    decimal Of(string underlyingSymbol);
}
