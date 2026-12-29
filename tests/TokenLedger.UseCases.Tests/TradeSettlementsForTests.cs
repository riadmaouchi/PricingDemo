using TokenLedger.Entities;

namespace TokenLedger.UseCases.Tests;

internal sealed class TradeSettlementsForTests : ITradeSettlements
{
    public static readonly OptionHolding Held = new("client-1", new DeliveredOption(Guid.NewGuid(), "ETH", new DateOnly(2027, 1, 29), 3_000m, "Put"), 4m);

    public List<OptionHolding> Holdings { get; } = [Held];

    public List<TradeSettlement> Registered { get; } = [];

    public List<(Guid TradeId, DateTimeOffset Now)> Tried { get; } = [];

    public HashSet<Guid> Unpaid { get; } = [];

    public List<Guid> Payable { get; } = [];

    public List<int> CountsRead { get; } = [];

    public List<(string? AccountId, bool AwaitingOnly)> Filters { get; } = [];

    public Task RegisterAsync(TradeSettlement settlement, CancellationToken cancellationToken)
    {
        Registered.Add(settlement);
        return Task.CompletedTask;
    }

    public Task<SettlementOutcome> DeliverAgainstPaymentAsync(Guid tradeId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        Tried.Add((tradeId, now));
        return Task.FromResult(Unpaid.Contains(tradeId) ? SettlementOutcome.Awaiting(MovementRefusal.NotEnoughTokens) : SettlementOutcome.Settled);
    }

    public Task<IReadOnlyList<Guid>> ListPayableAsync(int count, CancellationToken cancellationToken)
    {
        CountsRead.Add(count);
        return Task.FromResult<IReadOnlyList<Guid>>(Payable);
    }

    public Task<IReadOnlyList<TradeSettlement>> ListAsync(string? accountId, bool awaitingOnly, int count, CancellationToken cancellationToken)
    {
        CountsRead.Add(count);
        Filters.Add((accountId, awaitingOnly));
        return Task.FromResult<IReadOnlyList<TradeSettlement>>(Registered);
    }

    public Task<DateTimeOffset?> FirstTradedAtAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Registered.Min(settlement => (DateTimeOffset?)settlement.TradedAt));

    public Task<IReadOnlyList<TradeSettlement>> ListTradedAsync(DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<TradeSettlement>>([.. Registered.Where(settlement => settlement.TradedAt >= from && settlement.TradedAt < before)]);

    public Task<IReadOnlyList<OptionHolding>> ListHoldingsAsync(string accountId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<OptionHolding>>([.. Holdings.Where(holding => holding.AccountId == accountId)]);
}
