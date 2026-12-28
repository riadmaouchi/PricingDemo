using Microsoft.EntityFrameworkCore;
using Npgsql;
using TokenLedger.Entities;
using TokenLedger.UseCases;

namespace TokenLedger.Adapters.Persistence;

public sealed class EntityFrameworkTokenLedger(TokenLedgerDbContext context) : ITokenLedger
{
    private const string UniqueViolation = "23505";

    public async Task<MovementOutcome> RecordAsync(TokenMovement movement, CancellationToken cancellationToken)
    {
        try
        {
            return await context.Database.CreateExecutionStrategy().ExecuteAsync(
                movement,
                (_, asked, token) => RecordInOneTransactionAsync(asked, token),
                verifySucceeded: null,
                cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: UniqueViolation, TableName: "token_movements" })
        {
            context.ChangeTracker.Clear();
            if (await RepeatedAsync(movement, cancellationToken) is { } repeated)
            {
                return repeated;
            }

            throw;
        }
    }

    public async Task<TokenAccount?> FindAccountAsync(string accountId, CancellationToken cancellationToken) =>
        await context.Accounts.AsNoTracking().SingleOrDefaultAsync(account => account.AccountId == accountId, cancellationToken) is { } record
            ? AccountOf(record)
            : null;

    public async Task<IReadOnlyList<TokenMovement>> ListMovementsAsync(string accountId, int count, CancellationToken cancellationToken) =>
        [.. (await context.Movements.AsNoTracking()
                .Where(movement => movement.FromAccount == accountId || movement.ToAccount == accountId)
                .OrderByDescending(movement => movement.Sequence)
                .Take(count)
                .ToListAsync(cancellationToken))
            .Select(MovementOf)];

    public Task<ReserveAudit> AuditAsync(CancellationToken cancellationToken) =>
        context.Database.SqlQuery<ReserveAudit>(
            $"""
            SELECT
                coalesce((SELECT dollars FROM token_ledger.token_reserve), 0) AS "ReserveDollars",
                coalesce((SELECT tokens_in_circulation FROM token_ledger.token_reserve), 0) AS "TokensInCirculation",
                coalesce((SELECT sum(balance) FROM token_ledger.token_accounts), 0) AS "TokensHeldByAccounts",
                coalesce((SELECT sum(dollars_awaiting_issuance) FROM token_ledger.token_accounts), 0) AS "DollarsAwaitingIssuance",
                coalesce((SELECT sum(CASE kind WHEN 'Deposit' THEN amount WHEN 'Redemption' THEN -amount ELSE 0 END) FROM token_ledger.token_movements), 0) AS "DollarsOfTheMovements",
                coalesce((SELECT sum(CASE kind WHEN 'Issuance' THEN amount WHEN 'Redemption' THEN -amount ELSE 0 END) FROM token_ledger.token_movements), 0) AS "TokensOfTheMovements"
            """).SingleAsync(cancellationToken);

    private async Task<MovementOutcome> RecordInOneTransactionAsync(TokenMovement movement, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            List<string> accountIds = [.. movement.Accounts.Distinct()];
            var accountRecords = await LockAccountsAsync(accountIds, cancellationToken);
            if (await RepeatedAsync(movement, cancellationToken) is { } repeated)
            {
                return repeated;
            }

            var reserveRecord = movement.ChangesTheReserve ? await LockReserveAsync(cancellationToken) : new TokenReserveRecord();
            var accounts = accountRecords.ConvertAll(AccountOf);
            var audit = movement.Kind == MovementKind.Issuance ? await AuditAsync(cancellationToken) : null;
            var page = new LedgerPage(accounts, new TokenReserve(reserveRecord.Dollars, reserveRecord.TokensInCirculation), audit);
            if (page.Record(movement) is { } refusal)
            {
                return MovementOutcome.Refused(refusal);
            }

            foreach (var (record, account) in accountRecords.Zip(accounts))
            {
                (record.Balance, record.DollarsAwaitingIssuance) = (account.Balance, account.DollarsAwaitingIssuance);
            }

            (reserveRecord.Dollars, reserveRecord.TokensInCirculation) = (page.Reserve.Dollars, page.Reserve.TokensInCirculation);
            context.Movements.Add(RecordOf(movement));
            await context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return MovementOutcome.Of(movement);
        }
        finally
        {
            context.ChangeTracker.Clear();
        }
    }

    private async Task<List<TokenAccountRecord>> LockAccountsAsync(List<string> accountIds, CancellationToken cancellationToken)
    {
        await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO token_ledger.token_accounts (account_id, balance, dollars_awaiting_issuance)
            SELECT account_id, 0, 0 FROM unnest({accountIds}) AS account_id ORDER BY account_id COLLATE "C"
            ON CONFLICT (account_id) DO NOTHING
            """,
            cancellationToken);
        return await context.Accounts
            .FromSql($"""SELECT * FROM token_ledger.token_accounts WHERE account_id = ANY ({accountIds}) ORDER BY account_id COLLATE "C" FOR UPDATE""")
            .ToListAsync(cancellationToken);
    }

    private async Task<TokenReserveRecord> LockReserveAsync(CancellationToken cancellationToken)
    {
        await context.Database.ExecuteSqlAsync(
            $"INSERT INTO token_ledger.token_reserve (reserve_id, dollars, tokens_in_circulation) VALUES ({TokenReserveRecord.OnlyReserveId}, 0, 0) ON CONFLICT (reserve_id) DO NOTHING",
            cancellationToken);
        return (await context.Reserves.FromSql($"SELECT * FROM token_ledger.token_reserve FOR UPDATE").ToListAsync(cancellationToken)).Single();
    }

    private async Task<MovementOutcome?> RepeatedAsync(TokenMovement movement, CancellationToken cancellationToken) =>
        await context.Movements.AsNoTracking().SingleOrDefaultAsync(recorded => recorded.MovementId == movement.MovementId, cancellationToken) is { } record
            ? MovementOutcome.Repeated(movement, MovementOf(record))
            : null;

    private static TokenAccount AccountOf(TokenAccountRecord record) => new(record.AccountId, record.Balance, record.DollarsAwaitingIssuance);

    private static TokenMovement MovementOf(TokenMovementRecord record)
    {
        var origin = new MovementOrigin(record.RequestedBy, record.RequestedAt, record.Reference);
        return Enum.Parse<MovementKind>(record.Kind) switch
        {
            MovementKind.Deposit => TokenMovement.Deposit(record.MovementId, record.ToAccount!, record.Amount, origin),
            MovementKind.Issuance => TokenMovement.Issuance(record.MovementId, record.ToAccount!, record.Amount, origin),
            MovementKind.Transfer => TokenMovement.Transfer(record.MovementId, record.FromAccount!, record.ToAccount!, record.Amount, origin),
            _ => TokenMovement.Redemption(record.MovementId, record.FromAccount!, record.Amount, origin),
        };
    }

    private static TokenMovementRecord RecordOf(TokenMovement movement) => new()
    {
        MovementId = movement.MovementId,
        Kind = movement.Kind.ToString(),
        FromAccount = movement.FromAccount,
        ToAccount = movement.ToAccount,
        Amount = movement.Amount,
        RequestedBy = movement.Origin.RequestedBy,
        RequestedAt = movement.Origin.RequestedAt,
        Reference = movement.Origin.Reference,
    };
}
