using System.Collections.Concurrent;
using Pricing.Entities;
using Pricing.UseCases;

namespace Pricing.Grains.Tests;

public sealed class ListedChainsForTests : IListedOptionChainCatalog, IUnderlyingPricingParametersCatalog
{
    public static readonly ListedChainsForTests Shared = new();

    private readonly ConcurrentDictionary<OptionChainKey, OptionChain> chains = new();
    private readonly ConcurrentDictionary<string, UnderlyingPricingParameters> parameters = new(StringComparer.Ordinal);

    public void List(OptionChain chain) => chains[chain.Key] = chain;

    public void Define(string underlyingSymbol, UnderlyingPricingParameters underlyingParameters) => parameters[underlyingSymbol] = underlyingParameters;

    public const string UnreachableUnderlying = "UNREACHABLE";

    public Task<OptionChain?> FindListedChainAsync(OptionChainKey chainKey, CancellationToken cancellationToken) =>
        chainKey.UnderlyingSymbol == UnreachableUnderlying
            ? throw new PricingReferenceDataUnavailableException($"Listed option chain {chainKey} unavailable")
            : Task.FromResult(chains.GetValueOrDefault(chainKey));

    public Task<UnderlyingPricingParameters?> FindCurrentAsync(string underlyingSymbol, CancellationToken cancellationToken) =>
        Task.FromResult(parameters.GetValueOrDefault(underlyingSymbol));
}
