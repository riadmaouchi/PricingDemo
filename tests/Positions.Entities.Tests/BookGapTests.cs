namespace Positions.Entities.Tests;

public sealed class BookGapTests
{
    private static readonly Guid Request = Guid.NewGuid();
    private static readonly Guid Option = Guid.NewGuid();

    [Fact]
    public void A_leg_booked_as_it_was_settled_leaves_no_gap() =>
        BookGap.Of(new SettledLegBooking(Request, Option, -2m, -2.0m)).ShouldBeNull();

    [Fact]
    public void A_leg_settled_without_any_trade_is_not_booked() =>
        BookGap.Of(new SettledLegBooking(Request, Option, -2m, null)).ShouldBe(new BookGap(BookGapKind.TradeNotBooked, Option, Request, -2m, 0m));

    [Theory]
    [InlineData(2)]
    [InlineData(-1)]
    [InlineData(0)]
    public void A_leg_booked_on_the_other_side_or_for_another_quantity_is_booked_differently(int booked) =>
        BookGap.Of(new SettledLegBooking(Request, Option, -2m, booked)).ShouldBe(new BookGap(BookGapKind.TradeBookedDifferently, Option, Request, -2m, booked));

    [Fact]
    public void A_booking_without_a_settled_request_is_never_settled() =>
        BookGap.Of(new UnsettledBooking(Request, Option, 3m)).ShouldBe(new BookGap(BookGapKind.TradeNeverSettled, Option, Request, 0m, 3m));

    [Fact]
    public void A_position_equal_to_its_trades_leaves_no_gap() =>
        BookGap.Of(new PositionAgainstItsTrades(Option, 3m, 3.0m)).ShouldBeNull();

    [Fact]
    public void A_position_apart_from_its_trades_expects_what_was_traded() =>
        BookGap.Of(new PositionAgainstItsTrades(Option, 5m, 3m)).ShouldBe(new BookGap(BookGapKind.PositionApartFromItsTrades, Option, null, 3m, 5m));

    [Fact]
    public void An_expired_position_should_hold_nothing()
    {
        var position = OptionPosition.Restore(new PositionedOption(Option, "BTC", new DateOnly(2026, 12, 25), 62_000m, OptionRight.Call), -4m, 500m, 0m, 1, null, 1);

        BookGap.OfExpired(position).ShouldBe(new BookGap(BookGapKind.ExpiredPositionNotSettled, Option, null, 0m, -4m));
    }
}
