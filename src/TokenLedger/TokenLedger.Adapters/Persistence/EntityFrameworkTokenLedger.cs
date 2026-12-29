using Messaging.Outbox;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using TokenLedger.Entities;
using TokenLedger.UseCases;

namespace TokenLedger.Adapters.Persistence;

public sealed class EntityFrameworkTokenLedger(TokenLedgerDbContext context, IOutbox outbox) : ITokenLedger
{
    private const string UniqueViolation = "23505";

    public Task<MovementOutcome> RecordAsync(TokenMovement movement, CancellationToken cancellationToken, decimal? pledgeToKeep = null) =>
        InOneTransactionAsync(movement, token => context.RecordInTheTransactionAsync(movement, token, pledgeToKeep), cancellationToken);

    public Task<MovementOutcome> IssueWithTwoPeopleAsync(IssuanceRequest asked, CancellationToken cancellationToken) =>
        InOneTransactionAsync(asked.Movement, token => RequestOrApproveAsync(asked, token), cancellationToken);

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

    public async Task<IReadOnlyList<IssuanceRequest>> ListIssuanceRequestsAsync(DateTimeOffset requestedAfter, CancellationToken cancellationToken) =>
        [.. (await context.IssuanceRequests.AsNoTracking()
                .Where(request => request.RequestedAt > requestedAfter)
                .OrderBy(request => request.RequestedAt)
                .ToListAsync(cancellationToken))
            .Select(ToRequest)];

    public Task<ReserveAudit> AuditAsync(CancellationToken cancellationToken) => context.AuditAsync(cancellationToken);

    private async Task<MovementOutcome> InOneTransactionAsync(TokenMovement movement, Func<CancellationToken, Task<MovementOutcome>> record, CancellationToken cancellationToken)
    {
        try
        {
            return await context.Database.CreateExecutionStrategy().ExecuteAsync(
                record,
                async (_, recorded, token) =>
                {
                    await using var transaction = await context.Database.BeginTransactionAsync(token);
                    try
                    {
                        var outcome = await recorded(token);
                        if (outcome.ChangesTheLedger || outcome.AwaitsApproval)
                        {
                            await transaction.CommitAsync(token);
                        }

                        return outcome;
                    }
                    finally
                    {
                        context.ChangeTracker.Clear();
                    }
                },
                verifySucceeded: null,
                cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: UniqueViolation, TableName: "token_movements" or "issuance_requests" })
        {
            context.ChangeTracker.Clear();
            return await context.RepeatedAsync(movement, cancellationToken) ?? MovementOutcome.Refused(MovementRefusal.MovementIdAlreadyUsed);
        }
    }

    private async Task<MovementOutcome> RequestOrApproveAsync(IssuanceRequest asked, CancellationToken cancellationToken)
    {
        var accounts = await context.LockAccountsAsync([asked.AccountId], cancellationToken);
        if (await context.RepeatedAsync(asked.Movement, cancellationToken) is { } repeated)
        {
            return repeated;
        }

        var record = await context.IssuanceRequests.SingleOrDefaultAsync(request => request.MovementId == asked.MovementId, cancellationToken);
        var kept = record is null ? null : ToRequest(record);
        switch (asked.StepAfter(kept))
        {
            case IssuanceStep.Requested:
                return await KeepAsync(asked, accounts, cancellationToken);
            case IssuanceStep.Approved:
                context.IssuanceRequests.Remove(record!);
                return await ApproveAsync(kept!.ApprovedWith(asked), cancellationToken);
            case IssuanceStep.AwaitsAnotherPerson:
                return MovementOutcome.AwaitingApproval;
            default:
                return MovementOutcome.Refused(MovementRefusal.MovementIdAlreadyUsed);
        }
    }

    private async Task<MovementOutcome> KeepAsync(IssuanceRequest asked, List<TokenAccountRecord> accounts, CancellationToken cancellationToken)
    {
        if ((await context.OpenPageAsync(asked.Movement, accounts, null, cancellationToken)).Page.RefusalOf(asked.Movement) is { } refusal)
        {
            return MovementOutcome.Refused(refusal);
        }

        context.ChangeTracker.Clear();
        var forgottenBefore = (asked.RequestedAt - IssuanceRequest.Lifetime).ToUniversalTime();
        await context.IssuanceRequests.Where(request => request.RequestedAt <= forgottenBefore).ExecuteDeleteAsync(cancellationToken);
        context.IssuanceRequests.Add(new IssuanceRequestRecord
        {
            MovementId = asked.MovementId,
            AccountId = asked.AccountId,
            Amount = asked.Amount,
            RequestedBy = asked.RequestedBy.Name,
            RequestedBySubject = asked.RequestedBy.Subject,
            RequestedAt = asked.RequestedAt.ToUniversalTime(),
        });
        outbox.Tell(LedgerDecision.OfRequest(asked));
        await context.SaveChangesAsync(cancellationToken);
        return MovementOutcome.AwaitingApproval;
    }

    private Task<MovementOutcome> ApproveAsync(TokenMovement issuance, CancellationToken cancellationToken)
    {
        outbox.Tell(LedgerDecision.OfApproval(issuance));
        return context.RecordInTheTransactionAsync(issuance, cancellationToken);
    }

    private static IssuanceRequest ToRequest(IssuanceRequestRecord record) =>
        new(record.MovementId, record.AccountId, record.Amount, new LedgerPerson(record.RequestedBySubject, record.RequestedBy), record.RequestedAt);
}
