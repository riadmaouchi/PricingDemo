namespace TokenLedger.Entities.Tests;

public sealed class LedgerGapTests
{
    private static readonly DeliveredOption Call = new(Guid.NewGuid(), "BTC", new DateOnly(2027, 1, 29), 62_000m, "Call");

    private static DeskTrade Trade(decimal deskQuantity = 2m, decimal premium = 3_000m) => new(Guid.NewGuid(), deskQuantity, premium);

    [Theory]
    [InlineData(true, -2)]
    [InlineData(false, 2)]
    public void What_the_client_buys_the_desk_sells(bool isBoughtByTheClient, int deskQuantity)
    {
        var settlement = TradeSettlement.WithTheDesk(Guid.NewGuid(), "client-1", isBoughtByTheClient, Call, 2m, 1_500m, DateTimeOffset.UnixEpoch);

        DeskTrade.Of(settlement).ShouldBe(new DeskTrade(settlement.TradeId, deskQuantity, 3_000m));
    }

    [Fact]
    public void The_same_trades_have_no_gap_whatever_their_order()
    {
        var (first, second) = (Trade(), Trade(-1m, 20m));

        LedgerGap.Between([first, second], [second, first]).ShouldBeEmpty();
    }

    [Fact]
    public void A_trade_one_side_does_not_have_is_told_with_what_the_other_keeps()
    {
        var (lostByTheLedger, lostByTheBook) = (Trade(), Trade());

        LedgerGap.Between([lostByTheLedger], [lostByTheBook]).ShouldBe(
        [
            new LedgerGap(LedgerGapKind.TradeNotInTheLedger, lostByTheLedger.TradeId, lostByTheLedger, null),
            new LedgerGap(LedgerGapKind.TradeNotInTheBook, lostByTheBook.TradeId, null, lostByTheBook),
        ]);
    }

    [Theory]
    [InlineData(-2, 3_000)]
    [InlineData(2, 3_001)]
    public void A_trade_kept_with_another_side_or_premium_is_told_once(int deskQuantity, int premium)
    {
        var booked = Trade();
        var kept = new DeskTrade(booked.TradeId, deskQuantity, premium);

        LedgerGap.Between([booked], [kept]).ShouldBe([new LedgerGap(LedgerGapKind.TradeKeptDifferently, booked.TradeId, booked, kept)]);
    }
}
