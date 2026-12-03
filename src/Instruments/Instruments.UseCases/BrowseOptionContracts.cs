using Instruments.Entities;

namespace Instruments.UseCases;

public sealed class BrowseOptionContracts(IOptionContractRepository repository)
{
    public const int MaximumPageSize = 500;

    public Task<OptionContract?> FindByIdAsync(Guid optionId, CancellationToken cancellationToken) =>
        repository.FindByIdAsync(optionId, cancellationToken);

    public Task<IReadOnlyList<OptionContract>> ListChainAsync(OptionChainKey chainKey, CancellationToken cancellationToken) =>
        repository.ListChainAsync(chainKey with { UnderlyingSymbol = OptionChainListing.NormalizeUnderlyingSymbol(chainKey.UnderlyingSymbol) }, cancellationToken);

    public Task<IReadOnlyList<DateOnly>> ListExpiriesAsync(string underlyingSymbol, CancellationToken cancellationToken) =>
        repository.ListExpiriesAsync(OptionChainListing.NormalizeUnderlyingSymbol(underlyingSymbol), cancellationToken);

    public Task<IReadOnlyList<ListedExpiry>> ListTradedExpiriesAsync(DateOnly today, CancellationToken cancellationToken) =>
        repository.ListListedExpiriesAsync(today, cancellationToken);

    public const int MaximumUnderlyingSuggestions = 100;

    public Task<IReadOnlyList<string>> ListUnderlyingSymbolsAsync(string? symbolPrefix, int requestedLimit, CancellationToken cancellationToken) =>
        repository.ListUnderlyingSymbolsAsync(
            string.IsNullOrWhiteSpace(symbolPrefix) ? string.Empty : OptionChainListing.NormalizeUnderlyingSymbol(symbolPrefix),
            Math.Clamp(requestedLimit, 1, MaximumUnderlyingSuggestions),
            cancellationToken);

    public Task<IReadOnlyList<OptionContract>> ListPageAsync(string? underlyingSymbol, string? afterSymbol, int requestedPageSize, CancellationToken cancellationToken) =>
        repository.ListPageAfterSymbolAsync(
            underlyingSymbol is null ? null : OptionChainListing.NormalizeUnderlyingSymbol(underlyingSymbol),
            afterSymbol,
            Math.Clamp(requestedPageSize, 1, MaximumPageSize),
            cancellationToken);
}
