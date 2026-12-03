namespace PricingParameters.UseCases;

public interface IRiskFreeRateSource
{
    Task<double?> FindCurrentRiskFreeRateAsync(CancellationToken cancellationToken);
}
