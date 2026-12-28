using Microsoft.EntityFrameworkCore;
using TokenLedger.Entities;
using TokenLedger.UseCases;

namespace TokenLedger.Adapters.Persistence;

internal static class LedgerTransactions
{
    public static Task<ReserveAudit> AuditAsync(this TokenLedgerDbContext context, CancellationToken cancellationToken) =>
        context.Database.SqlQuery<ReserveAudit>(
            $"""
            SELECT
                coalesce((SELECT dollars FROM token_ledger.token_reserve), 0) AS "ReserveDollars",
                coalesce((SELECT tokens_in_circulation FROM token_ledger.token_reserve), 0) AS "TokensInCirculation",
                coalesce((SELECT sum(balance + pledged) FROM token_ledger.token_accounts), 0) AS "TokensHeldByAccounts",
                coalesce((SELECT sum(dollars_awaiting_issuance) FROM token_ledger.token_accounts), 0) AS "DollarsAwaitingIssuance",
                coalesce((SELECT sum(CASE kind WHEN 'Deposit' THEN amount WHEN 'Redemption' THEN -amount ELSE 0 END) FROM token_ledger.token_movements), 0) AS "DollarsOfTheMovements",
                coalesce((SELECT sum(CASE kind WHEN 'Issuance' THEN amount WHEN 'Redemption' THEN -amount ELSE 0 END) FROM token_ledger.token_movements), 0) AS "TokensOfTheMovements"
            """).SingleAsync(cancellationToken);

    public static async Task<MovementOutcome> RecordInTheTransactionAsync(this TokenLedgerDbContext context, TokenMovement movement, CancellationToken cancellationToken, decimal? pledgeToKeep = null)
    {
        var accountRecords = await context.LockAccountsAsync([.. movement.Accounts.Distinct()], cancellationToken);
        if (await context.RepeatedAsync(movement, cancellationToken) is { } repeated)
        {
            return repeated;
        }

        var (accounts, reserveRecord, page) = await context.OpenPageAsync(movement, accountRecords, pledgeToKeep, cancellationToken);
        if (page.Record(movement) is { } refusal)
        {
            return MovementOutcome.Refused(refusal);
        }

        foreach (var (record, account) in accountRecords.Zip(accounts))
        {
            (record.Balance, record.DollarsAwaitingIssuance, record.Pledged) = (account.Balance, account.DollarsAwaitingIssuance, account.Pledged);
        }

        (reserveRecord.Dollars, reserveRecord.TokensInCirculation) = (page.Reserve.Dollars, page.Reserve.TokensInCirculation);
        context.Movements.Add(RecordOf(movement));
        await context.SaveChangesAsync(cancellationToken);
        return MovementOutcome.Of(movement);
    }

    public static async Task<(List<TokenAccount> Accounts, TokenReserveRecord Reserve, LedgerPage Page)> OpenPageAsync(
        this TokenLedgerDbContext context, TokenMovement movement, List<TokenAccountRecord> accountRecords, decimal? pledgeToKeep, CancellationToken cancellationToken)
    {
        var reserveRecord = movement.ChangesTheReserve ? await context.LockReserveAsync(cancellationToken) : new TokenReserveRecord();
        var accounts = accountRecords.ConvertAll(ToAccount);
        var audit = movement.Kind == MovementKind.Issuance ? await context.AuditAsync(cancellationToken) : null;
        var page = new LedgerPage(accounts, new TokenReserve(reserveRecord.Dollars, reserveRecord.TokensInCirculation), audit, pledgeToKeep);
        return (accounts, reserveRecord, page);
    }

    public static async Task<List<TokenAccountRecord>> LockAccountsAsync(this TokenLedgerDbContext context, List<string> accountIds, CancellationToken cancellationToken)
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

    public static Task<int> ChangeHoldingAsync(this TokenLedgerDbContext context, string accountId, DeliveredOption option, decimal quantity, CancellationToken cancellationToken) =>
        context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO token_ledger.option_holdings AS held
                (account_id, option_id, underlying_symbol, expiry_date, strike, option_right, quantity)
            VALUES
                ({accountId}, {option.OptionId}, {option.UnderlyingSymbol}, {option.ExpiryDate}, {option.Strike}, {option.Right}, {quantity})
            ON CONFLICT (account_id, option_id) DO UPDATE SET quantity = held.quantity + excluded.quantity
            """,
            cancellationToken);

    private static async Task<TokenReserveRecord> LockReserveAsync(this TokenLedgerDbContext context, CancellationToken cancellationToken)
    {
        await context.Database.ExecuteSqlAsync(
            $"INSERT INTO token_ledger.token_reserve (reserve_id, dollars, tokens_in_circulation) VALUES ({TokenReserveRecord.OnlyReserveId}, 0, 0) ON CONFLICT (reserve_id) DO NOTHING",
            cancellationToken);
        return (await context.Reserves.FromSql($"SELECT * FROM token_ledger.token_reserve FOR UPDATE").ToListAsync(cancellationToken)).Single();
    }

    public static async Task<MovementOutcome?> RepeatedAsync(this TokenLedgerDbContext context, TokenMovement movement, CancellationToken cancellationToken) =>
        await context.Movements.AsNoTracking().SingleOrDefaultAsync(recorded => recorded.MovementId == movement.MovementId, cancellationToken) is { } record
            ? MovementOutcome.Repeated(movement, record.ToMovement())
            : null;

    public static TokenAccount ToAccount(this TokenAccountRecord record) =>
        new(record.AccountId, record.Balance, record.DollarsAwaitingIssuance, record.Pledged, record.ToFreeze());

    public static AccountFreeze? ToFreeze(this TokenAccountRecord record) =>
        
        record is { FrozenAt: { } frozenAt, FrozenBy: { } name, FrozenBySubject: { } subject, FreezeReason: { } reason }
            ? new AccountFreeze(reason, new LedgerPerson(subject, name), frozenAt)
            : null;

    public static OptionHolding ToHolding(this OptionHoldingRecord record) =>
        new(record.AccountId, new DeliveredOption(record.OptionId, record.UnderlyingSymbol, record.ExpiryDate, record.Strike, record.OptionRight), record.Quantity);

    public static TokenMovement ToMovement(this TokenMovementRecord record)
    {
        var origin = new MovementOrigin(record.RequestedBy, record.RequestedAt, record.Reference, record.ApprovedBy);
        return Enum.Parse<MovementKind>(record.Kind) switch
        {
            MovementKind.Deposit => TokenMovement.Deposit(record.MovementId, record.ToAccount!, record.Amount, origin),
            MovementKind.Issuance => TokenMovement.Issuance(record.MovementId, record.ToAccount!, record.Amount, origin),
            MovementKind.Transfer => TokenMovement.Transfer(record.MovementId, record.FromAccount!, record.ToAccount!, record.Amount, origin),
            MovementKind.Pledge => TokenMovement.Pledge(record.MovementId, record.FromAccount!, record.Amount, origin),
            MovementKind.PledgeRelease => TokenMovement.PledgeRelease(record.MovementId, record.ToAccount!, record.Amount, origin),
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
        ApprovedBy = movement.Origin.ApprovedBy,
    };
}
