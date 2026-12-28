using RequestHistory.Entities;

namespace RequestHistory.UseCases.Tests;

public sealed class TradeInstantTests
{
    private static readonly DateTimeOffset TradedAt = new(2026, 12, 28, 14, 0, 0, TimeSpan.Zero);

    private static ArchivedRequest RequestWith(ArchivedTrade? trade, params ArchivedDecision[] decisions) =>
        new(Guid.NewGuid(), "ada", "Call", [], 1m, TradedAt.AddMinutes(-1), TradedAt.AddMinutes(5), trade is null ? RequestOutcome.Expired : RequestOutcome.Traded, trade, null, decisions);

    private static ArchivedDecision Decision(string kind, DateTimeOffset at) => new(at, "ada", kind, string.Empty);

    [Fact]
    public void A_trade_is_dated_by_the_decision_that_made_it_and_never_by_the_settlement()
    {
        var trade = new ArchivedTrade(Guid.NewGuid(), "Buy", 100m);

        RequestWith(trade, Decision("Requested", TradedAt.AddMinutes(-1)), Decision("Traded", TradedAt), Decision("Restored", TradedAt.AddMinutes(1))).TradedAt.ShouldBe(TradedAt);
        RequestWith(trade, Decision("Requested", TradedAt.AddMinutes(-1))).TradedAt.ShouldBeNull();
        RequestWith(null, Decision("Traded", TradedAt)).TradedAt.ShouldBeNull();
    }
}
