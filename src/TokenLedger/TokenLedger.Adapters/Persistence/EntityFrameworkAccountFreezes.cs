using Messaging.Outbox;
using Microsoft.EntityFrameworkCore;
using TokenLedger.Entities;
using TokenLedger.UseCases;

namespace TokenLedger.Adapters.Persistence;

public sealed class EntityFrameworkAccountFreezes(TokenLedgerDbContext context, IOutbox outbox) : IAccountFreezes
{
    public Task<FreezeRefusal?> FreezeAsync(FrozenAccount frozen, CancellationToken cancellationToken) =>
        DecideAsync(frozen.AccountId, account => (account.FreezeWith(frozen.Freeze), LedgerDecision.OfFreeze(frozen)), cancellationToken);

    public Task<FreezeRefusal?> LiftAsync(string accountId, LedgerPerson liftedBy, DateTimeOffset liftedAt, string reason, CancellationToken cancellationToken) =>
        DecideAsync(
            accountId,
            account => account.Freeze is { } freeze
                ? (account.LiftFreeze(liftedBy), LedgerDecision.OfLiftedFreeze(new FrozenAccount(accountId, freeze), liftedAt, liftedBy, reason))
                : (FreezeRefusal.NotFrozen, null),
            cancellationToken);

    public async Task<IReadOnlyList<FrozenAccount>> ListAsync(CancellationToken cancellationToken) =>
        [.. (await context.Accounts.AsNoTracking().Where(account => account.FrozenAt != null).OrderBy(account => account.FrozenAt).ToListAsync(cancellationToken))
            .Select(account => new FrozenAccount(account.AccountId, account.ToFreeze()!))];

    private Task<FreezeRefusal?> DecideAsync(string accountId, Func<TokenAccount, (FreezeRefusal? Refusal, LedgerDecision? Decision)> decide, CancellationToken cancellationToken) =>
        context.Database.CreateExecutionStrategy().ExecuteAsync(
            (AccountId: accountId, Decide: decide),
            (_, asked, token) => DecideInOneTransactionAsync(asked.AccountId, asked.Decide, token),
            verifySucceeded: null,
            cancellationToken);

    private async Task<FreezeRefusal?> DecideInOneTransactionAsync(
        string accountId, Func<TokenAccount, (FreezeRefusal? Refusal, LedgerDecision? Decision)> decide, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var record = (await context.LockAccountsAsync([accountId], cancellationToken)).Single();
            var account = record.ToAccount();
            var (refusal, decision) = decide(account);
            if (refusal is not null)
            {
                return refusal;
            }

            (record.FreezeReason, record.FrozenAt) = (account.Freeze?.Reason, account.Freeze?.FrozenAt.ToUniversalTime());
            (record.FrozenBy, record.FrozenBySubject) = (account.Freeze?.FrozenBy.Name, account.Freeze?.FrozenBy.Subject);
            outbox.Tell(decision!);
            await context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return null;
        }
        finally
        {
            context.ChangeTracker.Clear();
        }
    }
}
