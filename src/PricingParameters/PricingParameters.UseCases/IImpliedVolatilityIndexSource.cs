namespace PricingParameters.UseCases;

public interface IImpliedVolatilityIndexSource
{
    Task<double?> FindCurrentImpliedVolatilityAsync(string underlyingSymbol, CancellationToken cancellationToken);
}
