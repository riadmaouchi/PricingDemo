using TokenLedger.Entities;

namespace TokenLedger.UseCases;

public sealed class SettleTrades(ITradeSettlements settlements, TimeProvider timeProvider)
{
    public const int MostSettledAtOnce = 100;

    public async Task<SettlementOutcome> SettleAsync(TradeSettlement settlement, CancellationToken cancellationToken)
    {
        await settlements.RegisterAsync(settlement, cancellationToken);
        return await settlements.DeliverAgainstPaymentAsync(settlement.TradeId, timeProvider.GetUtcNow(), cancellationToken);
    }

    public async Task<int> SettleWhatCanNowBePaidAsync(CancellationToken cancellationToken)
    {
        var settled = 0;
        foreach (var tradeId in await settlements.ListPayableAsync(MostSettledAtOnce, cancellationToken))
        {
            if ((await settlements.DeliverAgainstPaymentAsync(tradeId, timeProvider.GetUtcNow(), cancellationToken)).IsSettled)
            {
                settled++;
            }
        }

        return settled;
    }
}

public sealed class BrowseSettlements(ITradeSettlements settlements)
{
    public const int MostSettlements = 200;

    public Task<IReadOnlyList<TradeSettlement>> ListAsync(string? accountId, bool awaitingOnly, int count, CancellationToken cancellationToken) =>
        settlements.ListAsync(string.IsNullOrWhiteSpace(accountId) ? null : accountId, awaitingOnly, Math.Clamp(count, 1, MostSettlements), cancellationToken);

    public Task<IReadOnlyList<OptionHolding>> ListHoldingsAsync(string accountId, CancellationToken cancellationToken) =>
        settlements.ListHoldingsAsync(accountId, cancellationToken);
}
