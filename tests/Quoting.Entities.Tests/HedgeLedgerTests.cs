namespace Quoting.Entities.Tests;

public sealed class HedgeLedgerTests
{
    private static readonly DateTimeOffset Midnight = new(2027, 1, 5, 0, 0, 0, TimeSpan.Zero);

    private static HedgeLedger CompleteLedger() => new(DateTimeOffset.MinValue, []);

    [Fact]
    public void What_was_held_at_midnight_earns_the_move_of_the_day_and_what_was_traded_the_move_since_its_price()
    {
        var ledger = CompleteLedger();
        ledger.Record("BTC", 2m, 200m, 5m, Midnight.AddMinutes(-1));
        ledger.Record("BTC", 1m, 110m, 3m, Midnight);
        ledger.Record("BTC", -0.5m, -60m, 1m, Midnight.AddHours(3));

        var movement = ledger.MovementSince(Midnight, "BTC", 2.5m);

        movement.ShouldBe(new HedgeMovement(2m, 0.5m, 50m, 4m));
        movement.ResultAt(100m, 130m).ShouldBe((2m * 30m) + (0.5m * 130m) - 50m - 4m);
    }

    [Fact]
    public void A_result_needs_the_price_of_midnight_only_for_what_was_held_then()
    {
        new HedgeMovement(0m, 2m, 190m, 1m).ResultAt(null, 100m).ShouldBe(9m);
        new HedgeMovement(1m, 2m, 190m, 1m).ResultAt(null, 100m).ShouldBeNull();
        new HedgeMovement(1m, 0m, 0m, 0m).ResultAt(90m, null).ShouldBeNull();
        new HedgeMovement(0m, 2m, 190m, 1m).ResultAt(90m, null).ShouldBeNull();
    }

    [Fact]
    public void Hedges_bought_and_sold_back_keep_their_result_without_any_price()
    {
        new HedgeMovement(0m, 0m, -25m, 4m).ResultAt(null, null).ShouldBe(21m);
    }

    [Fact]
    public void A_hedge_closed_today_after_being_held_at_midnight_still_needs_both_prices()
    {
        new HedgeMovement(2m, -2m, -230m, 1m).ResultAt(100m, 130m).ShouldBe(29m);
        new HedgeMovement(2m, -2m, -230m, 1m).ResultAt(null, 130m).ShouldBeNull();
    }

    [Fact]
    public void Trades_of_one_quarter_of_an_hour_are_kept_as_one_flow_per_underlying()
    {
        var ledger = CompleteLedger();
        ledger.Record("ETH", 1m, 30m, 1m, Midnight.AddMinutes(16));
        ledger.Record("BTC", 1m, 100m, 1m, Midnight.AddMinutes(15));
        ledger.Record("BTC", 2m, 210m, 2m, Midnight.AddMinutes(29));
        ledger.Record("BTC", 1m, 99m, 0m, Midnight.AddMinutes(14));

        ledger.ListFlows().ShouldBe(
        [
            new HedgeFlow("BTC", Midnight, 1m, 99m, 0m),
            new HedgeFlow("BTC", Midnight.AddMinutes(15), 3m, 310m, 3m),
            new HedgeFlow("ETH", Midnight.AddMinutes(15), 1m, 30m, 1m),
        ]);
        ledger.UnderlyingsTradedSince(Midnight).ShouldBe(["BTC", "ETH"]);
        ledger.UnderlyingsTradedSince(Midnight.AddMinutes(30)).ShouldBeEmpty();
    }

    [Fact]
    public void Flows_older_than_a_day_and_two_hours_are_forgotten_and_the_ledger_says_so()
    {
        var ledger = CompleteLedger();
        ledger.Record("BTC", 1m, 100m, 0m, Midnight);
        ledger.Record("BTC", 1m, 100m, 0m, Midnight.AddMinutes(15));
        ledger.Record("BTC", 1m, 100m, 0m, Midnight + HedgeLedger.Span);
        ledger.CompleteSince.ShouldBe(DateTimeOffset.MinValue);

        ledger.Record("BTC", 1m, 100m, 0m, Midnight + HedgeLedger.Span + TimeSpan.FromMinutes(15));

        ledger.CompleteSince.ShouldBe(Midnight.AddMinutes(15));
        ledger.ListFlows().Count.ShouldBe(3);
        ledger.Covers(Midnight.AddMinutes(15)).ShouldBeTrue();
        ledger.Covers(Midnight.AddMinutes(14)).ShouldBeFalse();
    }

    [Fact]
    public void A_ledger_opened_during_the_day_does_not_cover_the_quarter_it_was_opened_in()
    {
        var ledger = new HedgeLedger(Midnight.AddMinutes(5), []);

        ledger.Covers(Midnight).ShouldBeFalse();
        ledger.Covers(Midnight.AddMinutes(5)).ShouldBeFalse();
        ledger.Covers(Midnight.AddMinutes(15)).ShouldBeTrue();
    }

    [Fact]
    public void A_ledger_read_back_goes_on_from_the_flows_it_kept()
    {
        var kept = new HedgeFlow("BTC", Midnight, 1m, 100m, 1m);
        var ledger = new HedgeLedger(Midnight, [kept]);

        ledger.Record("BTC", 1m, 101m, 1m, Midnight.AddMinutes(1));

        ledger.ListFlows().ShouldBe([new HedgeFlow("BTC", Midnight, 2m, 201m, 2m)]);
        ledger.CompleteSince.ShouldBe(Midnight);
    }
}
