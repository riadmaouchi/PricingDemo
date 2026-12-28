using Microsoft.EntityFrameworkCore;
using TokenLedger.Entities;
using TokenLedger.UseCases;

namespace TokenLedger.Adapters.Persistence;

public sealed class EntityFrameworkTradeSettlements(TokenLedgerDbContext context) : ITradeSettlements
{
    public Task RegisterAsync(TradeSettlement settlement, CancellationToken cancellationToken) =>
        context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO token_ledger.trade_settlements
                (trade_id, buyer, seller, option_id, underlying_symbol, expiry_date, strike, option_right, quantity, premium, traded_at)
            VALUES
                ({settlement.TradeId}, {settlement.Buyer}, {settlement.Seller}, {settlement.Option.OptionId}, {settlement.Option.UnderlyingSymbol}, {settlement.Option.ExpiryDate},
                 {settlement.Option.Strike}, {settlement.Option.Right}, {settlement.Quantity}, {settlement.Premium}, {settlement.TradedAt.ToUniversalTime()})
            ON CONFLICT (trade_id) DO NOTHING
            """,
            cancellationToken);

    public Task<SettlementOutcome> DeliverAgainstPaymentAsync(Guid tradeId, DateTimeOffset now, CancellationToken cancellationToken) =>
        context.Database.CreateExecutionStrategy().ExecuteAsync(
            (TradeId: tradeId, Now: now),
            (_, asked, token) => DeliverInOneTransactionAsync(asked.TradeId, asked.Now, token),
            verifySucceeded: null,
            cancellationToken);

    public async Task<IReadOnlyList<Guid>> ListPayableAsync(int count, CancellationToken cancellationToken) =>
        await context.Settlements.AsNoTracking()
            .Where(settlement => settlement.SettledAt == null
                && (settlement.Premium == 0m || context.Accounts.Any(account => account.AccountId == settlement.Buyer && account.Balance >= settlement.Premium)))
            .OrderBy(settlement => settlement.TradedAt)
            .Select(settlement => settlement.TradeId)
            .Take(count)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<TradeSettlement>> ListAsync(string? accountId, bool awaitingOnly, int count, CancellationToken cancellationToken) =>
        [.. (await context.Settlements.AsNoTracking()
                .Where(settlement => accountId == null || settlement.Buyer == accountId || settlement.Seller == accountId)
                .Where(settlement => !awaitingOnly || settlement.SettledAt == null)
                .OrderByDescending(settlement => settlement.TradedAt)
                .Take(count)
                .ToListAsync(cancellationToken))
            .Select(SettlementOf)];

    public async Task<IReadOnlyList<OptionHolding>> ListHoldingsAsync(string accountId, CancellationToken cancellationToken) =>
        [.. (await context.Holdings.AsNoTracking()
                .Where(holding => holding.AccountId == accountId && holding.Quantity != 0m)
                .OrderBy(holding => holding.ExpiryDate).ThenBy(holding => holding.UnderlyingSymbol).ThenBy(holding => holding.Strike)
                .ToListAsync(cancellationToken))
            .Select(holding => new OptionHolding(holding.AccountId, new DeliveredOption(holding.OptionId, holding.UnderlyingSymbol, holding.ExpiryDate, holding.Strike, holding.OptionRight), holding.Quantity))];

    private async Task<SettlementOutcome> DeliverInOneTransactionAsync(Guid tradeId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var record = (await context.Settlements
                .FromSql($"SELECT * FROM token_ledger.trade_settlements WHERE trade_id = {tradeId} FOR UPDATE")
                .ToListAsync(cancellationToken)).Single();
            var settlement = SettlementOf(record);
            if (settlement.IsSettled)
            {
                return SettlementOutcome.Settled;
            }

            if (await PayAsync(settlement, now, cancellationToken) is { } refusal)
            {
                return SettlementOutcome.Awaiting(refusal);
            }

            await DeliverAsync(settlement.Buyer, settlement, settlement.Quantity, cancellationToken);
            await DeliverAsync(settlement.Seller, settlement, -settlement.Quantity, cancellationToken);
            record.SettledAt = now.ToUniversalTime();
            await context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return SettlementOutcome.Settled;
        }
        finally
        {
            context.ChangeTracker.Clear();
        }
    }

    private async Task<MovementRefusal?> PayAsync(TradeSettlement settlement, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (settlement.IsDeliveredFree)
        {
            await context.LockAccountsAsync([settlement.Buyer, settlement.Seller], cancellationToken);
            return null;
        }

        return (await context.RecordInTheTransactionAsync(settlement.PaymentAt(now), cancellationToken)).Refusal;
    }

    private Task<int> DeliverAsync(string accountId, TradeSettlement settlement, decimal quantity, CancellationToken cancellationToken) =>
        context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO token_ledger.option_holdings AS held
                (account_id, option_id, underlying_symbol, expiry_date, strike, option_right, quantity)
            VALUES
                ({accountId}, {settlement.Option.OptionId}, {settlement.Option.UnderlyingSymbol}, {settlement.Option.ExpiryDate}, {settlement.Option.Strike}, {settlement.Option.Right}, {quantity})
            ON CONFLICT (account_id, option_id) DO UPDATE SET quantity = held.quantity + excluded.quantity
            """,
            cancellationToken);

    private static TradeSettlement SettlementOf(TradeSettlementRecord record) => new(
        record.TradeId,
        record.Buyer,
        record.Seller,
        new DeliveredOption(record.OptionId, record.UnderlyingSymbol, record.ExpiryDate, record.Strike, record.OptionRight),
        record.Quantity,
        record.Premium,
        record.TradedAt,
        record.SettledAt);
}
