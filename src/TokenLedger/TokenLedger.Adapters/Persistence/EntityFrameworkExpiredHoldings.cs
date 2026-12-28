using Microsoft.EntityFrameworkCore;
using TokenLedger.Entities;
using TokenLedger.UseCases;

namespace TokenLedger.Adapters.Persistence;

public sealed class EntityFrameworkExpiredHoldings(TokenLedgerDbContext context) : IExpiredHoldings
{
    public async Task<IReadOnlyList<OptionHolding>> ListOfClientsAsync(DateOnly expiringUntil, CancellationToken cancellationToken) =>
        [.. (await context.Holdings.AsNoTracking()
                .Where(holding => holding.Quantity != 0m && holding.ExpiryDate <= expiringUntil && holding.AccountId != TradeSettlement.DeskAccount)
                .OrderBy(holding => holding.ExpiryDate).ThenBy(holding => holding.AccountId).ThenBy(holding => holding.OptionId)
                .ToListAsync(cancellationToken))
            .Select(holding => holding.ToHolding())];

    public async Task<decimal?> FindDeliveryPriceAsync(Expiry expiry, CancellationToken cancellationToken) =>
        (await context.DeliveryPrices.AsNoTracking()
            .SingleOrDefaultAsync(kept => kept.UnderlyingSymbol == expiry.UnderlyingSymbol && kept.ExpiryDate == expiry.Date, cancellationToken))?.Price;

    public Task KeepDeliveryPriceAsync(Expiry expiry, decimal deliveryPrice, CancellationToken cancellationToken) =>
        context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO token_ledger.delivery_prices (underlying_symbol, expiry_date, price)
            VALUES ({expiry.UnderlyingSymbol}, {expiry.Date}, {deliveryPrice})
            ON CONFLICT (underlying_symbol, expiry_date) DO NOTHING
            """,
            cancellationToken);

    public Task<bool> CloseAgainstPaymentAsync(ExpiryResult result, DateTimeOffset now, CancellationToken cancellationToken) =>
        context.Database.CreateExecutionStrategy().ExecuteAsync(
            (Result: result, Now: now),
            (_, asked, token) => CloseInOneTransactionAsync(asked.Result, asked.Now, token),
            verifySucceeded: null,
            cancellationToken);

    private async Task<bool> CloseInOneTransactionAsync(ExpiryResult result, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var accounts = await context.LockAccountsAsync([result.Client, TradeSettlement.DeskAccount], cancellationToken);
            var held = await context.Holdings.AsNoTracking()
                .Where(holding => holding.AccountId == result.Client && holding.OptionId == result.Option.OptionId)
                .Select(holding => holding.Quantity)
                .SingleAsync(cancellationToken);
            if (held != result.Quantity)
            {
                return false;
            }

            if (result.PledgeUsedAt(accounts.Single(account => account.AccountId == result.Payer).ToAccount(), now) is { } released)
            {
                await context.RecordInTheTransactionAsync(released, cancellationToken, pledgeToKeep: 0m);
            }

            if (!result.IsWorthless && (await context.RecordInTheTransactionAsync(result.PaymentAt(now), cancellationToken)).Refusal is not null)
            {
                return false;
            }

            await context.ChangeHoldingAsync(result.Client, result.Option, -result.Quantity, cancellationToken);
            await context.ChangeHoldingAsync(TradeSettlement.DeskAccount, result.Option, result.Quantity, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return true;
        }
        finally
        {
            context.ChangeTracker.Clear();
        }
    }
}
