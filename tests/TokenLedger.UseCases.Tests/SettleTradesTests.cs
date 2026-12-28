using Microsoft.Extensions.Time.Testing;
using TokenLedger.Entities;

namespace TokenLedger.UseCases.Tests;

public sealed class SettleTradesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 28, 10, 0, 0, TimeSpan.Zero);

    private readonly TradeSettlementsForTests settlements = new();
    private readonly ReferencePegForTests peg = new();
    private readonly SettleTrades settleTrades;
    private readonly BrowseSettlements browseSettlements;

    public SettleTradesTests()
    {
        settleTrades = new SettleTrades(settlements, new ReadSettlementOpening(peg), new FakeTimeProvider(Now));
        browseSettlements = new BrowseSettlements(settlements);
    }

    private static TradeSettlement Trade() =>
        TradeSettlement.WithTheDesk(Guid.NewGuid(), "client-1", true, new DeliveredOption(Guid.NewGuid(), "BTC", new DateOnly(2027, 1, 29), 62_000m, "Call"), 1m, 100m, Now.AddSeconds(-1));

    [Fact]
    public async Task A_trade_is_registered_before_its_delivery_is_tried()
    {
        var trade = Trade();

        var outcome = await settleTrades.SettleAsync(trade, TestContext.Current.CancellationToken);

        outcome.ShouldBe(SettlementOutcome.Settled);
        settlements.Registered.ShouldBe([trade]);
        settlements.Tried.ShouldBe([(trade.TradeId, Now)]);
    }

    [Fact]
    public async Task A_trade_its_buyer_cannot_pay_stays_registered_and_waits()
    {
        var trade = Trade();
        settlements.Unpaid.Add(trade.TradeId);

        var outcome = await settleTrades.SettleAsync(trade, TestContext.Current.CancellationToken);

        outcome.ShouldBe(new SettlementOutcome(false, MovementRefusal.NotEnoughTokens));
        settlements.Registered.ShouldBe([trade]);
    }

    [Fact]
    public async Task Every_trade_that_can_now_be_paid_is_tried_and_only_the_settled_ones_are_counted()
    {
        Guid[] payable = [Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()];
        settlements.Payable.AddRange(payable);
        settlements.Unpaid.Add(payable[1]);

        (await settleTrades.SettleWhatCanNowBePaidAsync(TestContext.Current.CancellationToken)).ShouldBe(2);

        settlements.Tried.ShouldBe([.. payable.Select(tradeId => (tradeId, Now))]);
        settlements.CountsRead.ShouldBe([100]);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(50, 50)]
    [InlineData(1_000, 200)]
    public async Task The_settlements_are_read_within_a_bound(int asked, int read)
    {
        await browseSettlements.ListAsync("client-1", awaitingOnly: true, asked, TestContext.Current.CancellationToken);

        settlements.CountsRead.ShouldBe([read]);
        settlements.Filters.ShouldBe([("client-1", true)]);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    public async Task No_account_reads_the_settlements_of_every_account(string? accountId)
    {
        await browseSettlements.ListAsync(accountId, awaitingOnly: false, 10, TestContext.Current.CancellationToken);

        settlements.Filters.ShouldBe([(null, false)]);
    }

    [Fact]
    public async Task The_options_of_an_account_are_those_delivered_to_it() =>
        (await browseSettlements.ListHoldingsAsync("client-1", TestContext.Current.CancellationToken)).ShouldBe([TradeSettlementsForTests.Held]);

    [Fact]
    public async Task Nothing_is_settled_while_the_reference_stablecoin_has_lost_its_peg()
    {
        peg.Status = PegStatus.Lost;
        var trade = Trade();
        settlements.Payable.Add(trade.TradeId);

        var outcome = await settleTrades.SettleAsync(trade, TestContext.Current.CancellationToken);
        (outcome.IsSettled, outcome.Refusal).ShouldBe((false, null));
        (await settleTrades.SettleWhatCanNowBePaidAsync(TestContext.Current.CancellationToken)).ShouldBe(0);

        settlements.Registered.ShouldBe([trade]);
        settlements.Tried.ShouldBeEmpty();

        peg.Status = PegStatus.Held;
        (await settleTrades.SettleWhatCanNowBePaidAsync(TestContext.Current.CancellationToken)).ShouldBe(1);
    }

    [Theory]
    [InlineData(PegStatus.Unknown, true)]
    [InlineData(PegStatus.Held, true)]
    [InlineData(PegStatus.Strained, true)]
    [InlineData(PegStatus.Lost, false)]
    public async Task Only_a_lost_peg_closes_the_settlement(PegStatus status, bool isOpen)
    {
        peg.Status = status;

        var opening = await new ReadSettlementOpening(peg).ReadAsync(TestContext.Current.CancellationToken);

        opening.ShouldBe(new SettlementOpening("USDC", status));
        opening.IsOpen.ShouldBe(isOpen);
    }
}
