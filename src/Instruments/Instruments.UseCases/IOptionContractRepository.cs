using Instruments.Entities;

namespace Instruments.UseCases;

public interface IOptionContractRepository
{
    void AddRange(IEnumerable<OptionContract> contracts);

    Task<bool> ChainExistsAsync(OptionChainKey chainKey, CancellationToken cancellationToken);

    Task<OptionContract?> FindByIdAsync(Guid optionId, CancellationToken cancellationToken);

    Task<IReadOnlyList<OptionContract>> ListChainAsync(OptionChainKey chainKey, CancellationToken cancellationToken);

    Task<IReadOnlyList<DateOnly>> ListExpiriesAsync(string underlyingSymbol, CancellationToken cancellationToken);

    Task<IReadOnlyList<ListedExpiry>> ListListedExpiriesAsync(DateOnly fromExpiryDate, CancellationToken cancellationToken);

    Task<IReadOnlyList<string>> ListUnderlyingSymbolsAsync(string symbolPrefix, int limit, CancellationToken cancellationToken);

    Task<IReadOnlyList<OptionContract>> LoadChainForRevisionAsync(OptionChainKey chainKey, CancellationToken cancellationToken);

    Task<int> DeleteChainsExpiredBeforeAsync(DateOnly expiryDate, CancellationToken cancellationToken);

    Task<IReadOnlyList<OptionContract>> ListPageAfterSymbolAsync(string? underlyingSymbol, string? afterSymbol, int pageSize, CancellationToken cancellationToken);
}
