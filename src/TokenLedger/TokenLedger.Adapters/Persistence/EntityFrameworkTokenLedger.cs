using Microsoft.EntityFrameworkCore;
using Npgsql;
using TokenLedger.Entities;
using TokenLedger.UseCases;

namespace TokenLedger.Adapters.Persistence;

public sealed class EntityFrameworkTokenLedger(TokenLedgerDbContext context) : ITokenLedger
{
    private const string UniqueViolation = "23505";

    public async Task<MovementOutcome> RecordAsync(TokenMovement movement, CancellationToken cancellationToken, decimal? pledgeToKeep = null)
    {
        try
        {
            return await context.Database.CreateExecutionStrategy().ExecuteAsync(
                (Movement: movement, PledgeToKeep: pledgeToKeep),
                (_, asked, token) => RecordInOneTransactionAsync(asked.Movement, asked.PledgeToKeep, token),
                verifySucceeded: null,
                cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: UniqueViolation, TableName: "token_movements" })
        {
            context.ChangeTracker.Clear();
            if (await context.RepeatedAsync(movement, cancellationToken) is { } repeated)
            {
                return repeated;
            }

            throw;
        }
    }

    public async Task<TokenAccount?> FindAccountAsync(string accountId, CancellationToken cancellationToken) =>
        await context.Accounts.AsNoTracking().SingleOrDefaultAsync(account => account.AccountId == accountId, cancellationToken) is { } record
            ? record.ToAccount()
            : null;

    public async Task<IReadOnlyList<TokenMovement>> ListMovementsAsync(string accountId, int count, CancellationToken cancellationToken) =>
        [.. (await context.Movements.AsNoTracking()
                .Where(movement => movement.FromAccount == accountId || movement.ToAccount == accountId)
                .OrderByDescending(movement => movement.Sequence)
                .Take(count)
                .ToListAsync(cancellationToken))
            .Select(record => record.ToMovement())];

    public Task<ReserveAudit> AuditAsync(CancellationToken cancellationToken) => context.AuditAsync(cancellationToken);

    private async Task<MovementOutcome> RecordInOneTransactionAsync(TokenMovement movement, decimal? pledgeToKeep, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var outcome = await context.RecordInTheTransactionAsync(movement, cancellationToken, pledgeToKeep);
            if (outcome is { Recorded: not null, WasAlreadyRecorded: false })
            {
                await transaction.CommitAsync(cancellationToken);
            }

            return outcome;
        }
        finally
        {
            context.ChangeTracker.Clear();
        }
    }
}
