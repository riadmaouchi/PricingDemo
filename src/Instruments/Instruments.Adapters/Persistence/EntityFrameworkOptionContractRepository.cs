using Instruments.Entities;
using Instruments.UseCases;
using Microsoft.EntityFrameworkCore;

namespace Instruments.Adapters.Persistence;

public sealed class EntityFrameworkOptionContractRepository(InstrumentsDbContext dbContext) : IOptionContractRepository, IInstrumentsUnitOfWork
{
    public void AddRange(IEnumerable<OptionContract> contracts) => dbContext.OptionContracts.AddRange(contracts);

    public Task<bool> ChainExistsAsync(OptionChainKey chainKey, CancellationToken cancellationToken) =>
        dbContext.OptionContracts.AnyAsync(
            contract => contract.UnderlyingSymbol == chainKey.UnderlyingSymbol && contract.ExpiryDate == chainKey.ExpiryDate,
            cancellationToken);

    public Task<OptionContract?> FindByIdAsync(Guid optionId, CancellationToken cancellationToken) =>
        dbContext.OptionContracts.AsNoTracking().FirstOrDefaultAsync(contract => contract.Id == optionId, cancellationToken);

    public async Task<IReadOnlyList<OptionContract>> ListChainAsync(OptionChainKey chainKey, CancellationToken cancellationToken) =>
        await dbContext.OptionContracts.AsNoTracking()
            .Where(contract => contract.UnderlyingSymbol == chainKey.UnderlyingSymbol && contract.ExpiryDate == chainKey.ExpiryDate)
            .OrderBy(contract => contract.Strike)
            .ThenBy(contract => contract.Right)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<DateOnly>> ListExpiriesAsync(string underlyingSymbol, CancellationToken cancellationToken) =>
        await dbContext.OptionContracts.AsNoTracking()
            .Where(contract => contract.UnderlyingSymbol == underlyingSymbol)
            .Select(contract => contract.ExpiryDate)
            .Distinct()
            .OrderBy(expiryDate => expiryDate)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<ListedExpiry>> ListListedExpiriesAsync(DateOnly fromExpiryDate, CancellationToken cancellationToken)
    {
        var expiries = await dbContext.OptionContracts.AsNoTracking()
            .Where(contract => contract.ExpiryDate >= fromExpiryDate && contract.VenueListings.Any(listing => listing.DelistedAt == null))
            .GroupBy(contract => new { contract.UnderlyingSymbol, contract.ExpiryDate })
            .Select(expiry => new { expiry.Key.UnderlyingSymbol, expiry.Key.ExpiryDate, TradedContracts = expiry.Count() })
            .OrderBy(expiry => expiry.UnderlyingSymbol)
            .ThenBy(expiry => expiry.ExpiryDate)
            .ToListAsync(cancellationToken);
        return [.. expiries.Select(expiry => new ListedExpiry(expiry.UnderlyingSymbol, expiry.ExpiryDate, expiry.TradedContracts))];
    }

    public async Task<IReadOnlyList<string>> ListUnderlyingSymbolsAsync(string symbolPrefix, int limit, CancellationToken cancellationToken) =>
        await dbContext.OptionContracts.AsNoTracking()
            .Where(contract => contract.UnderlyingSymbol.StartsWith(symbolPrefix))
            .Select(contract => contract.UnderlyingSymbol)
            .Distinct()
            .OrderBy(underlyingSymbol => underlyingSymbol)
            .Take(limit)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<OptionContract>> ListPageAfterSymbolAsync(
        string? underlyingSymbol,
        string? afterSymbol,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var query = dbContext.OptionContracts.AsNoTracking();
        if (underlyingSymbol is not null)
        {
            query = query.Where(contract => contract.UnderlyingSymbol == underlyingSymbol);
        }

        if (afterSymbol is not null)
        {
            query = query.Where(contract => string.Compare(contract.Symbol, afterSymbol) > 0);
        }

        return await query.OrderBy(contract => contract.Symbol).Take(pageSize).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<OptionContract>> LoadChainForRevisionAsync(OptionChainKey chainKey, CancellationToken cancellationToken) =>
        await dbContext.OptionContracts
            .Where(contract => contract.UnderlyingSymbol == chainKey.UnderlyingSymbol && contract.ExpiryDate == chainKey.ExpiryDate)
            .ToListAsync(cancellationToken);

    public Task<int> DeleteChainsExpiredBeforeAsync(DateOnly expiryDate, CancellationToken cancellationToken) =>
        dbContext.OptionContracts.Where(contract => contract.ExpiryDate < expiryDate).ExecuteDeleteAsync(cancellationToken);

    public async Task CommitAsync(CancellationToken cancellationToken)
    {
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is Npgsql.PostgresException { SqlState: Npgsql.PostgresErrorCodes.UniqueViolation })
        {
            throw new ConcurrentListingException(exception);
        }
    }
}
