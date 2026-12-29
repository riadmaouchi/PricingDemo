using TokenLedger.Entities;

namespace TokenLedger.UseCases;

public sealed record SettlementOutcome(bool IsSettled, MovementRefusal? Refusal = null)
{
    public static readonly SettlementOutcome Settled = new(true);

    public static readonly SettlementOutcome HeldBack = new(false);

    public static SettlementOutcome Awaiting(MovementRefusal refusal) => new(false, refusal);
}

public interface ITradeSettlements
{
    Task RegisterAsync(TradeSettlement settlement, CancellationToken cancellationToken);

    Task<SettlementOutcome> DeliverAgainstPaymentAsync(Guid tradeId, DateTimeOffset now, CancellationToken cancellationToken);

    Task<IReadOnlyList<Guid>> ListPayableAsync(int count, CancellationToken cancellationToken);

    Task<IReadOnlyList<TradeSettlement>> ListAsync(string? accountId, bool awaitingOnly, int count, CancellationToken cancellationToken);

    Task<DateTimeOffset?> FirstTradedAtAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<TradeSettlement>> ListTradedAsync(DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken);

    Task<IReadOnlyList<OptionHolding>> ListHoldingsAsync(string accountId, CancellationToken cancellationToken);
}
