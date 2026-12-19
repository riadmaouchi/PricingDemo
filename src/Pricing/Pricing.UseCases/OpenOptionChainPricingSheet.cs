using Pricing.Entities;

namespace Pricing.UseCases;

public sealed class OpenOptionChainPricingSheet(
    IListedOptionChainCatalog chainCatalog,
    IUnderlyingPricingParametersCatalog pricingParametersCatalog)
{
    public async Task<OptionChainPricingSheet?> ExecuteAsync(OptionChainKey chainKey, TimeSpan spotStalenessThreshold, CancellationToken cancellationToken)
    {
        var chainTask = chainCatalog.FindListedChainAsync(chainKey, cancellationToken);
        var parametersTask = pricingParametersCatalog.FindCurrentAsync(chainKey.UnderlyingSymbol, cancellationToken);
        await Task.WhenAll(chainTask, parametersTask);
        return await chainTask is { } chain
            ? new OptionChainPricingSheet(chain, (await parametersTask)?.ForExpiry(chainKey.ExpiryDate), spotStalenessThreshold)
            : null;
    }
}
