using PricingParameters.Entities;

namespace PricingParameters.UseCases.Tests;

public sealed class InMemoryUnderlyingPricingParameters : IUnderlyingPricingParametersRepository, IPricingParametersChangeNotifier
{
    private readonly Dictionary<string, UnderlyingPricingParameters> stored = [with(StringComparer.Ordinal)];

    public List<(string UnderlyingSymbol, long Version)> PublishedChanges { get; } = [];

    public int CommitCount { get; private set; }

    public Task<UnderlyingPricingParameters?> FindAsync(string underlyingSymbol, CancellationToken cancellationToken) =>
        Task.FromResult(stored.GetValueOrDefault(underlyingSymbol));

    public Task<IReadOnlyList<UnderlyingPricingParameters>> ListAllAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<UnderlyingPricingParameters>>([.. stored.Values]);

    public void Add(UnderlyingPricingParameters parameters) => stored[parameters.UnderlyingSymbol] = parameters;

    public List<PricingParametersRevision> Revisions { get; } = [];

    public void Record(PricingParametersRevision revision) => Revisions.Add(revision);

    public Task<IReadOnlyList<PricingParametersRevision>> ListRevisionsAsync(string underlyingSymbol, int count, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<PricingParametersRevision>>(
            [.. Revisions.Where(revision => revision.UnderlyingSymbol == underlyingSymbol).OrderByDescending(revision => revision.Version).Take(count)]);

    public bool RejectNextCommitAsConcurrentChange { get; set; }

    public Task<bool> TryCommitAsync(CancellationToken cancellationToken)
    {
        if (RejectNextCommitAsConcurrentChange)
        {
            RejectNextCommitAsConcurrentChange = false;
            return Task.FromResult(false);
        }

        CommitCount++;
        return Task.FromResult(true);
    }

    public List<TraderPricingDecision> Decisions { get; } = [];

    public void NotifyDecided(TraderPricingDecision decision) => Decisions.Add(decision);

    public void NotifyChanged(UnderlyingPricingParameters parameters) => PublishedChanges.Add((parameters.UnderlyingSymbol, parameters.Version));
}
