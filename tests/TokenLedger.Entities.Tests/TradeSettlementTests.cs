namespace TokenLedger.Entities.Tests;

public sealed class TradeSettlementTests
{
    private static readonly DateTimeOffset TradedAt = new(2026, 12, 28, 10, 0, 0, TimeSpan.Zero);
    private static readonly DeliveredOption Call = new(Guid.Parse("0f6f8f0e-7c1c-4a52-9a53-1f3b6a3f2f10"), "BTC", new DateOnly(2027, 1, 29), 62_000m, "Call");

    private static TradeSettlement Trade(bool isBoughtByTheClient, decimal quantity = 2m, decimal dollarsPerUnit = 1_500.25m) =>
        TradeSettlement.WithTheDesk(Guid.Parse("7d8c9a50-08a6-4a44-8a1f-4f3f8f3f2f11"), "client-1", isBoughtByTheClient, Call, quantity, dollarsPerUnit, TradedAt);

    [Fact]
    public void The_buyer_pays_the_premium_and_the_seller_delivers()
    {
        var bought = Trade(isBoughtByTheClient: true);
        var sold = Trade(isBoughtByTheClient: false);

        (bought.Buyer, bought.Seller, bought.Premium).ShouldBe(("client-1", "desk", 3_000.5m));
        (sold.Buyer, sold.Seller, sold.Premium).ShouldBe(("desk", "client-1", 3_000.5m));
        (bought.Option, bought.Quantity, bought.TradedAt).ShouldBe((Call, 2m, TradedAt));
        bought.IsSettled.ShouldBeFalse();
        (bought with { SettledAt = TradedAt }).IsSettled.ShouldBeTrue();
    }

    [Fact]
    public void The_payment_carries_the_identifier_of_the_trade_so_a_trade_is_paid_once()
    {
        var trade = Trade(isBoughtByTheClient: true);

        var payment = trade.PaymentAt(TradedAt.AddSeconds(3));

        (payment.MovementId, payment.Kind, payment.FromAccount, payment.ToAccount, payment.Amount)
            .ShouldBe((trade.TradeId, MovementKind.Transfer, "client-1", "desk", 3_000.5m));
        payment.Origin.ShouldBe(new MovementOrigin("settlement", TradedAt.AddSeconds(3), $"premium {Call.OptionId}"));
    }

    [Fact]
    public void The_premium_is_rounded_to_the_decimals_of_the_token()
    {
        var trade = Trade(isBoughtByTheClient: true, 0.1m, 0.0000333m);

        trade.Premium.ShouldBe(0.000003m);
        TokenMovement.IsAmount(trade.Premium).ShouldBeTrue();
        trade.IsDeliveredFree.ShouldBeFalse();
    }

    [Fact]
    public void A_premium_below_the_smallest_token_is_delivered_free() =>
        Trade(isBoughtByTheClient: true, 0.1m, 0.000001m).IsDeliveredFree.ShouldBeTrue();
}
