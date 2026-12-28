using RequestHistory.Entities;

namespace RequestHistory.UseCases.Tests;

public sealed class ClientProfitsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 28, 14, 0, 0, TimeSpan.Zero);

    private static decimal MultiplierOf(string underlyingSymbol) => underlyingSymbol == "SPX" ? 100m : 1m;

    private static ArchivedRequest TradeWith(string clientId, string side, decimal price, decimal? mid, decimal? delta, decimal quantity = 1m, string underlyingSymbol = "BTC", params (long Horizon, decimal MarkOut)[] markOuts) =>
        new(
            Guid.NewGuid(),
            clientId,
            "Call",
            [new ArchivedLeg(Guid.NewGuid(), underlyingSymbol, new DateOnly(2026, 12, 31), 62_000m, "Call", 1, "Buy")],
            quantity,
            Now.AddMinutes(-2),
            Now,
            RequestOutcome.Traded,
            new ArchivedTrade(Guid.NewGuid(), side, price, mid, delta),
            null,
            [],
            [.. markOuts.Select(point => new ArchivedMarkOut(point.Horizon, 0m, point.MarkOut, Now))]);

    [Fact]
    public void The_margin_at_the_trade_and_the_move_of_the_next_minute_add_up_to_the_mark_out()
    {
        var bought = TradeWith("ada", "Buy", 105m, 100m, -30_000m, quantity: 2m, markOuts: [(1_000, 4m), (60_000, 3m)]);
        var sold = TradeWith("ada", "Sell", 96m, 100m, 20_000m, markOuts: [(60_000, 6m)]);

        var profit = ClientProfits.Of([bought, sold], MultiplierOf).ShouldHaveSingleItem();

        profit.ShouldBe(new ClientProfit("ada", 2, 2, 14m, -2m, 80_000m));
        (profit.MarginAtTrade + profit.MarketMove).ShouldBe((2 * 3m) + 6m);
    }

    [Fact]
    public void A_trade_that_cannot_be_measured_is_counted_and_left_out_of_the_amounts()
    {
        var profit = ClientProfits.Of(
            [
                TradeWith("ada", "Buy", 105m, null, -1m, markOuts: [(60_000, 3m)]),
                TradeWith("ada", "Buy", 105m, 100m, null, markOuts: [(60_000, 3m)]),
                TradeWith("ada", "Buy", 105m, 100m, -1m, markOuts: [(10_000, 3m)]),
                TradeWith("ada", "Buy", 105m, 100m, -1m) with { MarkOuts = null },
            ],
            MultiplierOf).ShouldHaveSingleItem();

        profit.ShouldBe(new ClientProfit("ada", 4, 0, 0m, 0m, 0m));
    }

    [Fact]
    public void Each_client_has_its_line_in_order_and_an_index_contract_counts_a_hundred_units()
    {
        var untraded = TradeWith("cyd", "Buy", 105m, 100m, -1m, markOuts: [(60_000, 3m)]) with { Trade = null, Outcome = RequestOutcome.Expired };

        ClientProfits.Of(
            [
                TradeWith("bob", "Buy", 105m, 100m, -10m, underlyingSymbol: "SPX", markOuts: [(60_000, 5m)]),
                TradeWith("ada", "Buy", 101m, 100m, -10m, markOuts: [(60_000, 1m)]),
                untraded,
            ],
            MultiplierOf).ShouldBe([new ClientProfit("ada", 1, 1, 1m, 0m, 10m), new ClientProfit("bob", 1, 1, 500m, 0m, 1_000m)]);
    }
}
