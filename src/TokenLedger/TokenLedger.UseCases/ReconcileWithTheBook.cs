using TokenLedger.Entities;

namespace TokenLedger.UseCases;

public interface ITradesOfTheBook
{
    Task<IReadOnlyList<DeskTrade>> ListAsync(DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken);
}

public sealed class ReconcileWithTheBook(ITradesOfTheBook book, ITradeSettlements settlements, TimeProvider timeProvider)
{
    public static readonly TimeSpan PeriodReconciled = TimeSpan.FromDays(7);
    public static readonly TimeSpan DeliveryGrace = TimeSpan.FromHours(1);

    public async Task<IReadOnlyList<LedgerGap>> FindGapsAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var (oldest, before) = (now - PeriodReconciled, now - DeliveryGrace);
        if (await settlements.FirstTradedAtAsync(cancellationToken) is not { } firstTradedAt || firstTradedAt >= before)
        {
            return [];
        }

        var from = firstTradedAt > oldest ? firstTradedAt : oldest;
        var kept = await settlements.ListTradedAsync(from, before, cancellationToken);
        return LedgerGap.Between(await book.ListAsync(from, before, cancellationToken), [.. kept.Select(DeskTrade.Of)]);
    }
}
