using Pricing.Entities;

namespace Pricing.UseCases;

public interface IListedOptionChainCatalog
{
    Task<OptionChain?> FindListedChainAsync(OptionChainKey chainKey, CancellationToken cancellationToken);
}

public interface IPastOptionChainCatalog
{
    Task<OptionChain?> FindChainListedAtAsync(OptionChainKey chainKey, DateTimeOffset listedAt, CancellationToken cancellationToken);
}
