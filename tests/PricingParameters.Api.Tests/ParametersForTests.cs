using PricingParameters.Entities;
using PricingParameters.UseCases;

namespace PricingParameters.Api.Tests;

internal sealed class ParametersForTests : IUnderlyingPricingParametersRepository, IPricingParametersChangeNotifier
{
    private readonly Dictionary<string, UnderlyingPricingParameters> stored = new(StringComparer.Ordinal);

    public bool RejectNextCommit { get; set; }

    public Task<UnderlyingPricingParameters?> FindAsync(string underlyingSymbol, CancellationToken cancellationToken) => Task.FromResult(stored.GetValueOrDefault(underlyingSymbol));

    public Task<IReadOnlyList<UnderlyingPricingParameters>> ListAllAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<UnderlyingPricingParameters>>([.. stored.Values]);

    public void Add(UnderlyingPricingParameters parameters) => stored[parameters.UnderlyingSymbol] = parameters;

    public void Record(PricingParametersRevision revision)
    {
    }

    public Task<IReadOnlyList<PricingParametersRevision>> ListRevisionsAsync(string underlyingSymbol, int count, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<PricingParametersRevision>>([]);

    public Task<bool> TryCommitAsync(CancellationToken cancellationToken)
    {
        var committed = !RejectNextCommit;
        RejectNextCommit = false;
        return Task.FromResult(committed);
    }

    public void NotifyDecided(TraderPricingDecision decision)
    {
    }

    public void NotifyChanged(UnderlyingPricingParameters parameters)
    {
    }
}
