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
        var chain = await chainTask;
        var parameters = await parametersTask;
        return chain is null ? null : new OptionChainPricingSheet(chain, parameters?.ForExpiry(chainKey.ExpiryDate), spotStalenessThreshold);
    }
}
