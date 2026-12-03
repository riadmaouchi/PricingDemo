using Microsoft.EntityFrameworkCore;
using PricingParameters.Entities;
using PricingParameters.UseCases;

namespace PricingParameters.Adapters.Persistence;

public sealed class EntityFrameworkUnderlyingPricingParametersRepository(PricingParametersDbContext dbContext) : IUnderlyingPricingParametersRepository
{
    public Task<UnderlyingPricingParameters?> FindAsync(string underlyingSymbol, CancellationToken cancellationToken) =>
        dbContext.UnderlyingPricingParameters.FirstOrDefaultAsync(parameters => parameters.UnderlyingSymbol == underlyingSymbol, cancellationToken);

    public async Task<IReadOnlyList<UnderlyingPricingParameters>> ListAllAsync(CancellationToken cancellationToken) =>
        await dbContext.UnderlyingPricingParameters.AsNoTracking().OrderBy(parameters => parameters.UnderlyingSymbol).ToListAsync(cancellationToken);

    public void Add(UnderlyingPricingParameters parameters) => dbContext.UnderlyingPricingParameters.Add(parameters);

    public void Record(PricingParametersRevision revision) => dbContext.Revisions.Add(revision);

    public async Task<IReadOnlyList<PricingParametersRevision>> ListRevisionsAsync(string underlyingSymbol, int count, CancellationToken cancellationToken) =>
        await dbContext.Revisions.AsNoTracking()
            .Where(revision => revision.UnderlyingSymbol == underlyingSymbol)
            .OrderByDescending(revision => revision.Version)
            .Take(count)
            .ToListAsync(cancellationToken);

    public async Task<bool> TryCommitAsync(CancellationToken cancellationToken)
    {
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException exception) when (exception is DbUpdateConcurrencyException || IsUniqueViolation(exception))
        {
            dbContext.ChangeTracker.Clear();
            return false;
        }
    }

    private static bool IsUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is Npgsql.PostgresException { SqlState: Npgsql.PostgresErrorCodes.UniqueViolation };
}
