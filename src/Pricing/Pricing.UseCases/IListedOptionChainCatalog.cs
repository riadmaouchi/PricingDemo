using Pricing.Entities;

namespace Pricing.UseCases;

public interface IListedOptionChainCatalog
{
    Task<OptionChain?> FindListedChainAsync(OptionChainKey chainKey, CancellationToken cancellationToken);
}
