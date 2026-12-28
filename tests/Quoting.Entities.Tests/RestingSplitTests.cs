using FsCheck.Xunit;

namespace Quoting.Entities.Tests;

public sealed class RestingSplitTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);

    private static VenueActivity Activity(string venue, decimal volume, decimal fee, params (decimal Price, decimal Units)[] trades) =>
        new(venue, fee, volume, [.. trades.Select(trade => new VenueTrade(At, trade.Price, trade.Units))]);

    [Fact]
    public void An_order_rests_on_each_venue_for_its_share_of_the_volume_and_pays_its_maker_fee()
    {
        var bid = RestingSlice.Rest(HedgeSide.Buy, 4m, 100m);

        var fills = RestingSplit.Fill(bid, [Activity("Kraken", 10m, 0.004m, (99m, 50m)), Activity("Binance", 30m, 0.001m, (99m, 2m), (99m, 0.5m))]);

        fills.Shares.ShouldBe([new VenueShare("Binance", 2.5m, 100m, 0.25m), new VenueShare("Kraken", 1m, 100m, 0.4m)]);
        (fills.Units, fills.Shown).ShouldBe((3.5m, 0.5m));
    }

    [Fact]
    public void A_venue_without_known_volume_gets_nothing_and_without_any_the_order_waits()
    {
        var offer = RestingSlice.Rest(HedgeSide.Sell, 2m, 100m);

        RestingSplit.Fill(offer, [Activity("Kraken", 0m, 0m, (101m, 9m))]).ShouldSatisfyAllConditions(
            fills => fills.Shares.ShouldBeEmpty(),
            fills => fills.Shown.ShouldBe(2m));
        RestingSplit.Fill(offer, [Activity("Kraken", 0m, 0m, (101m, 9m)), Activity("Bybit", 1m, 0m, (101m, 9m))]).Shares.ShouldBe([new VenueShare("Bybit", 2m, 100m, 0m)]);
    }

    [Fact]
    public void An_iceberg_shows_on_each_venue_its_share_of_the_shown_size()
    {
        var iceberg = RestingSlice.Restored(HedgeSide.Buy, 10m, 100m, 2m, 2m, 1m);

        var fills = RestingSplit.Fill(iceberg, [Activity("Kraken", 1m, 0m, (99m, 9m), (99m, 9m)), Activity("Bybit", 1m, 0m)]);

        fills.Shares.ShouldBe([new VenueShare("Kraken", 1.5m, 100m, 0m)]);
        fills.Shown.ShouldBe(1.5m);
    }

    [Fact]
    public void What_the_rounding_leaves_goes_to_the_busiest_venue()
    {
        var bid = RestingSlice.Rest(HedgeSide.Buy, 1m, 100m);

        var fills = RestingSplit.Fill(bid, [Activity("a", 1m, 0m, (99m, 9m)), Activity("b", 1m, 0m, (99m, 9m)), Activity("c", 1m, 0m, (99m, 9m))]);

        fills.Shares.Select(share => share.Units).ShouldBe([0.33333334m, 0.33333333m, 0.33333333m]);
    }

    [Fact]
    public void A_share_too_small_to_show_a_part_of_it_is_shown_whole()
    {
        var iceberg = RestingSlice.Rest(HedgeSide.Buy, 1m, 100m, 0.00000001m);

        var fills = RestingSplit.Fill(iceberg, [Activity("a", 3m, 0m), Activity("b", 1m, 0m, (99m, 9m))]);

        fills.Shares.ShouldBe([new VenueShare("b", 0.25m, 100m, 0m)]);
    }

    [Fact]
    public void An_order_already_filled_takes_nothing_more() =>
        RestingSplit.Fill(RestingSlice.Restored(HedgeSide.Buy, 1m, 100m, null, 1m, null), [Activity("a", 1m, 0m, (99m, 9m))]).Units.ShouldBe(0m);

    [Property]
    public bool The_venues_never_fill_more_than_what_was_left_to_fill(byte units, byte filled, (byte Volume, byte Traded)[] venues)
    {
        var whole = RestingSlice.Restored(HedgeSide.Buy, units + 1m, 100m, null, Math.Min(filled, units), null);

        var fills = RestingSplit.Fill(whole, venues.Select((venue, index) => Activity($"venue {index}", venue.Volume, 0m, (99m, venue.Traded))));

        return fills.Units <= whole.Units - whole.Filled && fills.Shown <= whole.Units - whole.Filled - fills.Units;
    }
}
