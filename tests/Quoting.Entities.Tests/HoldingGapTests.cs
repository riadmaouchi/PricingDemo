namespace Quoting.Entities.Tests;

public sealed class HoldingGapTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 29, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Expiry = new(2027, 1, 29);
    private static readonly Guid Near = Guid.NewGuid();
    private static readonly Guid Far = Guid.NewGuid();

    private static DateTimeOffset ExpiresAt(string underlyingSymbol, DateOnly expiryDate) => new(expiryDate.ToDateTime(new TimeOnly(8, 0)), TimeSpan.Zero);

    private static IReadOnlyList<HoldingGap> Between(BookedOption[] book, params DeskHolding[] desk) => HoldingGap.Between(book, desk, ExpiresAt, Now);

    [Fact]
    public void The_same_options_on_both_sides_have_no_gap() =>
        Between([new(Near, "BTC", Expiry, -2m), new(Far, "BTC", Expiry, 3m)], new DeskHolding("BTC", Expiry, [new(Far, 3m), new(Near, -2m)])).ShouldBeEmpty();

    [Fact]
    public void An_option_counted_on_one_side_only_or_with_another_quantity_is_a_gap() =>
        Between([new(Near, "BTC", Expiry, -2m), new(Far, "ETH", Expiry, 3m)], new DeskHolding("BTC", Expiry, [new(Near, -5m), new(Far, 1m)])).ShouldBe(
            [new HoldingGap("BTC", Expiry, Near, -2m, -5m), new HoldingGap("ETH", Expiry, Far, 3m, 0m), new HoldingGap("BTC", Expiry, Far, 0m, 1m)],
            ignoreOrder: true);

    [Fact]
    public void A_chain_whose_units_the_desk_never_kept_is_left_out() =>
        Between([new(Near, "BTC", Expiry, -2m), new(Far, "ETH", Expiry, 3m)], new DeskHolding("BTC", Expiry, null)).ShouldBe([new HoldingGap("ETH", Expiry, Far, 3m, 0m)]);

    [Fact]
    public void Hedges_on_the_underlying_are_not_options_of_the_book() =>
        Between([], new DeskHolding("BTC", DeskHedge.HeldWithoutExpiry, [new(HeldUnits.Underlying, 4m)])).ShouldBeEmpty();

    [Fact]
    public void An_expired_option_waits_for_its_settlement_without_being_a_gap()
    {
        var today = DateOnly.FromDateTime(Now.UtcDateTime);

        Between([new(Near, "BTC", today, 1m)], new DeskHolding("BTC", today, [new(Far, 2m)])).ShouldBeEmpty();
        Between([new(Near, "BTC", today.AddDays(1), 1m)]).ShouldHaveSingleItem().MissingUnits.ShouldBe(1m);
    }

    [Fact]
    public void A_gap_lasts_when_the_same_units_miss_whatever_was_traded_since()
    {
        var gap = new HoldingGap("BTC", Expiry, Near, 5m, 3m);

        gap.WasAlreadyIn([new HoldingGap("BTC", Expiry, Near, 4m, 2m)]).ShouldBeTrue();
        gap.WasAlreadyIn([new HoldingGap("BTC", Expiry, Near, 5m, 2m), new HoldingGap("BTC", Expiry, Far, 5m, 3m)]).ShouldBeFalse();
    }
}
