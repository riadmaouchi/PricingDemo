namespace Positions.Entities.Tests;

public sealed class ExpirySettlementTests
{
    private static readonly DateOnly Christmas = new(2026, 12, 25);
    private static readonly PositionedOption ChristmasCall = new(Guid.NewGuid(), "BTC", Christmas, 62_000m, OptionRight.Call);
    private static readonly PositionedOption ChristmasPut = ChristmasCall with { OptionId = Guid.NewGuid(), Right = OptionRight.Put };

    private static OptionPosition Holding(PositionedOption option, DeskSide side, decimal quantity, decimal price)
    {
        var position = new OptionPosition(option);
        position.Book(new BookedTrade(Guid.NewGuid(), option, side, quantity, price, new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero), new TradeOrigin(Guid.NewGuid(), "client-1", 1)));
        return position;
    }

    [Fact]
    public void An_option_settles_at_its_intrinsic_value_against_the_delivery_price()
    {
        ExpirySettlement.IntrinsicValueAt(ChristmasCall, 63_500m).ShouldBe(1_500m);
        ExpirySettlement.IntrinsicValueAt(ChristmasCall, 61_000m).ShouldBe(0m);
        ExpirySettlement.IntrinsicValueAt(ChristmasPut, 61_000m).ShouldBe(1_000m);
        ExpirySettlement.IntrinsicValueAt(ChristmasPut, 62_500m).ShouldBe(0m);
    }

    [Fact]
    public void Settlement_happens_at_eight_in_the_morning_of_the_expiry_in_universal_time()
    {
        ExpirySettlement.SettlesAt(Christmas).ShouldBe(new DateTimeOffset(2026, 12, 25, 8, 0, 0, TimeSpan.Zero));
    }

    [Fact]
    public void A_long_position_is_sold_back_at_intrinsic_value_and_its_profit_is_realized()
    {
        var position = Holding(ChristmasCall, DeskSide.Buy, 2m, 1_000m);

        var settlement = ExpirySettlement.SettlementOf(position, 63_500m);
        position.Book(settlement);

        (settlement.DeskSide, settlement.Quantity, settlement.Price, settlement.ExecutedAt).ShouldBe((DeskSide.Sell, 2m, 1_500m, ExpirySettlement.SettlesAt(Christmas)));
        settlement.Origin.ShouldBe(new TradeOrigin(Guid.Empty, ExpirySettlement.SettledBy, 0));
        (position.IsFlat, position.RealizedProfitAndLoss).ShouldBe((true, 1_000m));
    }

    [Fact]
    public void A_short_position_worthless_at_expiry_is_bought_back_for_nothing_and_keeps_its_premium()
    {
        var position = Holding(ChristmasPut, DeskSide.Sell, 3m, 400m);

        var settlement = ExpirySettlement.SettlementOf(position, 64_000m);
        position.Book(settlement);

        (settlement.DeskSide, settlement.Quantity, settlement.Price).ShouldBe((DeskSide.Buy, 3m, 0m));
        (position.IsFlat, position.RealizedProfitAndLoss).ShouldBe((true, 1_200m));
    }

    [Fact]
    public void One_option_settles_under_one_id_whoever_settles_it_and_a_flat_position_has_nothing_to_settle()
    {
        ExpirySettlement.SettlementIdOf(ChristmasCall).ShouldBe(ExpirySettlement.SettlementIdOf(ChristmasCall with { Strike = 1m }));
        ExpirySettlement.SettlementIdOf(ChristmasCall).ShouldNotBe(ExpirySettlement.SettlementIdOf(ChristmasPut));
        ExpirySettlement.SettlementIdOf(ChristmasCall).ShouldNotBe(ExpirySettlement.SettlementIdOf(ChristmasCall with { ExpiryDate = Christmas.AddDays(7) }));
        Should.Throw<InvalidOperationException>(() => ExpirySettlement.SettlementOf(new OptionPosition(ChristmasCall), 63_000m));
    }
}
