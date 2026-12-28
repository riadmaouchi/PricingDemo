using Microsoft.EntityFrameworkCore;
using TokenLedger.Entities;
using TokenLedger.UseCases;

namespace TokenLedger.Adapters.Persistence;

public sealed class EntityFrameworkMarginCalls(TokenLedgerDbContext context) : IMarginCalls
{
    public async Task<IReadOnlyList<string>> ListAccountsToMeasureAsync(CancellationToken cancellationToken) =>
        await context.Holdings.Where(holding => holding.Quantity < 0m && holding.AccountId != TradeSettlement.DeskAccount).Select(holding => holding.AccountId)
            .Union(context.MarginCalls.Where(call => call.MetAt == null).Select(call => call.AccountId))
            .OrderBy(accountId => accountId)
            .ToListAsync(cancellationToken);

    public async Task<bool> CallAsync(MarginCall call, CancellationToken cancellationToken) =>
        (await context.Database.SqlQuery<bool>(
            $"""
            INSERT INTO token_ledger.margin_calls (account_id, tokens_missing, called_at)
            VALUES ({call.AccountId}, {call.TokensMissing}, {call.CalledAt.ToUniversalTime()})
            ON CONFLICT (account_id) WHERE met_at IS NULL DO UPDATE SET tokens_missing = excluded.tokens_missing
            RETURNING xmax = 0 AS "Value"
            """).ToListAsync(cancellationToken)).Single();

    public async Task<bool> MeetAsync(string accountId, DateTimeOffset now, CancellationToken cancellationToken) =>
        await context.MarginCalls.Where(call => call.AccountId == accountId && call.MetAt == null)
            .ExecuteUpdateAsync(calls => calls.SetProperty(call => call.MetAt, now.ToUniversalTime()), cancellationToken) > 0;

    public async Task<IReadOnlyList<MarginCall>> ListAsync(string? accountId, bool openOnly, int count, CancellationToken cancellationToken) =>
        [.. (await context.MarginCalls.AsNoTracking()
                .Where(call => accountId == null || call.AccountId == accountId)
                .Where(call => !openOnly || call.MetAt == null)
                .OrderByDescending(call => call.CallId)
                .Take(count)
                .ToListAsync(cancellationToken))
            .Select(call => new MarginCall(call.AccountId, call.TokensMissing, call.CalledAt, call.MetAt))];
}
