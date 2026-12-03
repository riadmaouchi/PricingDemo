using Instruments.Entities;

namespace Instruments.UseCases.Tests;

public sealed class InMemoryOptionContracts : IOptionContractRepository, IInstrumentsUnitOfWork, IOptionContractListingNotifier
{
    private readonly List<OptionContract> pendingContracts = [];
    private readonly List<OptionChainKey> pendingNotifications = [];

    public List<OptionContract> CommittedContracts { get; } = [];

    public List<OptionChainKey> CommittedListingNotifications { get; } = [];

    public List<(OptionChainKey Chain, OptionChainRevision Revision)> RevisionNotifications { get; } = [];

    public void AddRange(IEnumerable<OptionContract> contracts) => pendingContracts.AddRange(contracts);

    public void NotifyChainListed(OptionChainKey chainKey, IReadOnlyList<OptionContract> contracts) => pendingNotifications.Add(chainKey);

    public void NotifyChainRevised(OptionChainKey chainKey, OptionChainRevision revision) => RevisionNotifications.Add((chainKey, revision));

    public Task<IReadOnlyList<OptionContract>> LoadChainForRevisionAsync(OptionChainKey chainKey, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<OptionContract>>(
            [.. CommittedContracts.Where(contract => contract.UnderlyingSymbol == chainKey.UnderlyingSymbol && contract.ExpiryDate == chainKey.ExpiryDate)]);

    public Task<int> DeleteChainsExpiredBeforeAsync(DateOnly expiryDate, CancellationToken cancellationToken) =>
        Task.FromResult(CommittedContracts.RemoveAll(contract => contract.ExpiryDate < expiryDate));

    public bool AnotherInstanceCommitsFirst { get; set; }

    public Task CommitAsync(CancellationToken cancellationToken)
    {
        if (AnotherInstanceCommitsFirst)
        {
            pendingContracts.Clear();
            pendingNotifications.Clear();
            throw new ConcurrentListingException(new InvalidOperationException("unique violation"));
        }

        CommittedContracts.AddRange(pendingContracts);
        CommittedListingNotifications.AddRange(pendingNotifications);
        pendingContracts.Clear();
        pendingNotifications.Clear();
        return Task.CompletedTask;
    }

    public Task<bool> ChainExistsAsync(OptionChainKey chainKey, CancellationToken cancellationToken) =>
        Task.FromResult(CommittedContracts.Exists(contract => contract.UnderlyingSymbol == chainKey.UnderlyingSymbol && contract.ExpiryDate == chainKey.ExpiryDate));

    public Task<OptionContract?> FindByIdAsync(Guid optionId, CancellationToken cancellationToken) =>
        Task.FromResult(CommittedContracts.Find(contract => contract.Id == optionId));

    public Task<IReadOnlyList<OptionContract>> ListChainAsync(OptionChainKey chainKey, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<OptionContract>>(
            [.. CommittedContracts.Where(contract => contract.UnderlyingSymbol == chainKey.UnderlyingSymbol && contract.ExpiryDate == chainKey.ExpiryDate)]);

    public Task<IReadOnlyList<DateOnly>> ListExpiriesAsync(string underlyingSymbol, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DateOnly>>(
            [.. CommittedContracts.Where(contract => contract.UnderlyingSymbol == underlyingSymbol).Select(contract => contract.ExpiryDate).Distinct().Order()]);

    public Task<IReadOnlyList<ListedExpiry>> ListListedExpiriesAsync(DateOnly fromExpiryDate, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ListedExpiry>>(
            [.. CommittedContracts
                .Where(contract => contract.ExpiryDate >= fromExpiryDate && contract.VenueListings.Any(listing => listing.IsActive))
                .GroupBy(contract => (contract.UnderlyingSymbol, contract.ExpiryDate))
                .Select(expiry => new ListedExpiry(expiry.Key.UnderlyingSymbol, expiry.Key.ExpiryDate, expiry.Count()))
                .OrderBy(expiry => expiry.UnderlyingSymbol, StringComparer.Ordinal)
                .ThenBy(expiry => expiry.ExpiryDate)]);

    public Task<IReadOnlyList<string>> ListUnderlyingSymbolsAsync(string symbolPrefix, int limit, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<string>>([.. CommittedContracts.Select(contract => contract.UnderlyingSymbol)
            .Where(symbol => symbol.StartsWith(symbolPrefix, StringComparison.Ordinal)).Distinct().Order(StringComparer.Ordinal).Take(limit)]);

    public Task<IReadOnlyList<OptionContract>> ListPageAfterSymbolAsync(string? underlyingSymbol, string? afterSymbol, int pageSize, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<OptionContract>>(
        [
            .. CommittedContracts
                .Where(contract => underlyingSymbol is null || contract.UnderlyingSymbol == underlyingSymbol)
                .Where(contract => afterSymbol is null || string.CompareOrdinal(contract.Symbol, afterSymbol) > 0)
                .OrderBy(contract => contract.Symbol, StringComparer.Ordinal)
                .Take(pageSize),
        ]);
}
