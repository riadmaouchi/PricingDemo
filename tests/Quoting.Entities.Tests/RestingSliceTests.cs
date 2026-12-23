namespace Quoting.Entities.Tests;

public sealed class RestingSliceTests
{
    private static readonly DateTimeOffset Morning = new(2026, 12, 21, 9, 0, 0, TimeSpan.Zero);

    private static VenueTrade TradeAt(decimal price, decimal quantity, int second = 0) => new(Morning.AddSeconds(second), price, quantity);

    [Fact]
    public void A_resting_bid_fills_at_its_limit_only_when_the_market_trades_below_it()
    {
        var bid = RestingSlice.Rest(HedgeSide.Buy, 2m, 100m);

        bid.MatchAgainst(TradeAt(100m, 5m)).ShouldBeNull();
        bid.MatchAgainst(TradeAt(101m, 5m)).ShouldBeNull();
        bid.MatchAgainst(TradeAt(99.5m, 0.5m, 1)).ShouldBe(new RestingFill(Morning.AddSeconds(1), 100m, 0.5m));
        bid.MatchAgainst(TradeAt(99m, 5m, 2)).ShouldBe(new RestingFill(Morning.AddSeconds(2), 100m, 1.5m));

        (bid.Filled, bid.IsDone, bid.Shown, bid.Hidden).ShouldBe((2m, true, 0m, 0m));
        bid.MatchAgainst(TradeAt(90m, 5m, 3)).ShouldBeNull();
    }

    [Fact]
    public void A_resting_offer_fills_only_when_the_market_trades_above_it()
    {
        var offer = RestingSlice.Rest(HedgeSide.Sell, 1m, 100m);

        offer.MatchAgainst(TradeAt(100m, 1m)).ShouldBeNull();
        offer.MatchAgainst(TradeAt(99m, 1m)).ShouldBeNull();
        offer.MatchAgainst(TradeAt(100.5m, 3m))!.Value.Units.ShouldBe(1m);
        offer.IsDone.ShouldBeTrue();
    }

    [Fact]
    public void An_iceberg_shows_part_of_its_size_and_shows_the_next_part_from_its_hidden_size_once_the_shown_part_fills()
    {
        var iceberg = RestingSlice.Rest(HedgeSide.Buy, 5m, 100m, shownSize: 2m);
        (iceberg.IsIceberg, iceberg.Shown, iceberg.Hidden).ShouldBe((true, 2m, 3m));

        iceberg.MatchAgainst(TradeAt(99m, 10m))!.Value.Units.ShouldBe(2m);
        (iceberg.Shown, iceberg.Hidden, iceberg.Filled).ShouldBe((2m, 1m, 2m));

        iceberg.MatchAgainst(TradeAt(99m, 1.5m))!.Value.Units.ShouldBe(1.5m);
        (iceberg.Shown, iceberg.Hidden).ShouldBe((0.5m, 1m));

        iceberg.MatchAgainst(TradeAt(99m, 10m))!.Value.Units.ShouldBe(0.5m);
        (iceberg.Shown, iceberg.Hidden).ShouldBe((1m, 0m));

        iceberg.MatchAgainst(TradeAt(99m, 10m))!.Value.Units.ShouldBe(1m);
        (iceberg.Filled, iceberg.Shown, iceberg.Hidden, iceberg.IsDone, iceberg.Fills.Count).ShouldBe((5m, 0m, 0m, true, 4));
    }

    [Fact]
    public void An_order_showing_its_whole_size_is_no_iceberg_and_a_trade_without_quantity_fills_nothing()
    {
        var bid = RestingSlice.Rest(HedgeSide.Buy, 2m, 100m, shownSize: 2m);

        (bid.IsIceberg, bid.Hidden).ShouldBe((false, 0m));
        bid.MatchAgainst(TradeAt(99m, 0m)).ShouldBeNull();
        bid.Filled.ShouldBe(0m);
    }

    [Theory]
    [InlineData(0.0, 100.0, null, RestingSliceRefusal.NothingToRest)]
    [InlineData(1.0, null, null, RestingSliceRefusal.NoLimitPrice)]
    [InlineData(1.0, 0.0, null, RestingSliceRefusal.NoLimitPrice)]
    [InlineData(1.0, 100.0, 0.0, RestingSliceRefusal.ShownSizeOutOfRange)]
    [InlineData(1.0, 100.0, 2.0, RestingSliceRefusal.ShownSizeOutOfRange)]
    public void A_resting_slice_needs_units_a_limit_and_a_shown_size_within_its_units(double units, double? limit, double? shown, RestingSliceRefusal refusal)
    {
        RestingSlice.RefusalOf((decimal)units, (decimal?)limit, (decimal?)shown).ShouldBe(refusal);
        Should.Throw<RestingSliceRefusedException>(() => RestingSlice.Rest(HedgeSide.Buy, (decimal)units, (decimal)(limit ?? 0), (decimal?)shown)).Refusal.ShouldBe(refusal);
        RestingSlice.RefusalOf(1m, 100m, 1m).ShouldBeNull();
    }

    [Fact]
    public void A_restored_slice_goes_on_from_what_it_had_filled_and_still_showed()
    {
        var iceberg = RestingSlice.Restored(HedgeSide.Buy, 3m, 100m, 1m, 1.5m, 0.5m);

        (iceberg.Filled, iceberg.Shown, iceberg.Hidden, iceberg.IsIceberg).ShouldBe((1.5m, 0.5m, 1m, true));
        iceberg.MatchAgainst(TradeAt(99m, 10m))!.Value.Units.ShouldBe(0.5m);
        iceberg.MatchAgainst(TradeAt(99m, 10m, 1))!.Value.Units.ShouldBe(1m);
        iceberg.IsDone.ShouldBeTrue();

        RestingSlice.Restored(HedgeSide.Buy, 3m, 100m, null, 1m, null).Shown.ShouldBe(2m);
        RestingSlice.Restored(HedgeSide.Buy, 3m, 100m, 1m, 2.75m, null).Shown.ShouldBe(0.25m);
    }
}
