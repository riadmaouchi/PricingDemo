namespace TokenLedger.Entities.Tests;

public sealed class ClientMarginTests
{
    private static MarginedOption Option(decimal quantity, StressedOption? stressed, string underlying = "BTC", decimal unitsPerContract = 1m) =>
        new(new OptionHolding("client", new DeliveredOption(Guid.NewGuid(), underlying, new DateOnly(2027, 1, 29), 62_000m, "Call"), quantity), unitsPerContract, stressed);

    private static StressedOption Worth(double now, Func<MarketMove, double> after) => new(now, [.. MarginMoves.All.Select(after)]);

    private static StressedOption RisingWithTheMarket(double now, double perPercent) => Worth(now, move => now + (move.SpotInPercent * perPercent));

    [Fact]
    public void The_market_moves_cover_fifteen_percent_and_ten_points_both_ways()
    {
        MarginMoves.All.Count.ShouldBe(21);
        MarginMoves.All.ShouldBeUnique();
        MarginMoves.All.ShouldContain(new MarketMove(0, 0));
        (MarginMoves.All.Min(move => move.SpotInPercent), MarginMoves.All.Max(move => move.SpotInPercent)).ShouldBe((-15, 15));
        (MarginMoves.All.Min(move => move.VolatilityInPoints), MarginMoves.All.Max(move => move.VolatilityInPoints)).ShouldBe((-10, 10));
    }

    [Fact]
    public void An_option_sold_requires_its_value_after_the_worst_move_for_every_unit()
    {
        ClientMargin.RequiredFor([Option(-2m, RisingWithTheMarket(1_000, 100), unitsPerContract: 100m)]).ShouldBe(500_000m);
    }

    [Fact]
    public void An_option_bought_covers_the_one_sold_on_the_same_underlying_move_by_move()
    {
        var sold = Option(-1m, RisingWithTheMarket(1_000, 100));

        ClientMargin.RequiredFor([sold, Option(1m, RisingWithTheMarket(400, 90))]).ShouldBe(750m);
        ClientMargin.RequiredFor([sold, Option(1m, RisingWithTheMarket(5_000, 100))]).ShouldBe(0m);
    }

    [Fact]
    public void An_option_on_another_underlying_covers_nothing()
    {
        ClientMargin.RequiredFor([Option(-1m, RisingWithTheMarket(1_000, 100)), Option(5m, RisingWithTheMarket(9_000, 0), "ETH"), Option(-1m, RisingWithTheMarket(10, -1), "SOL")])
            .ShouldBe(2_525m);
    }

    [Fact]
    public void A_sold_option_without_a_value_leaves_the_margin_unmeasured_and_a_bought_one_counts_for_nothing()
    {
        var sold = Option(-1m, RisingWithTheMarket(1_000, 100));
        var withoutAMove = Worth(1_000, move => move.SpotInPercent > 0 ? double.NaN : 1_000);

        ClientMargin.RequiredFor([sold, Option(-1m, null)]).ShouldBeNull();
        ClientMargin.RequiredFor([sold, Option(-1m, withoutAMove)]).ShouldBeNull();
        ClientMargin.RequiredFor([sold, Option(-1m, new StressedOption(1_000, [1_000]))]).ShouldBeNull();
        ClientMargin.RequiredFor([sold, Option(-1m, new StressedOption(double.NaN, RisingWithTheMarket(1, 0).ValuesAfterEachMove))]).ShouldBeNull();
        ClientMargin.RequiredFor([sold, Option(1m, null)]).ShouldBe(2_500m);
        ClientMargin.RequiredFor([]).ShouldBe(0m);
    }

    [Fact]
    public void A_value_known_for_good_is_the_same_after_every_move()
    {
        ClientMargin.RequiredFor([Option(-1m, StressedOption.Fixed(1_234.1m))]).ShouldBe(1_234.1m);
        StressedOption.Fixed(1_234.5m).IsMeasured.ShouldBeTrue();
    }

    [Fact]
    public void The_haircut_raises_the_pledge_needed_and_is_rounded_against_the_client()
    {
        var margin = new ClientMargin("client", 500m, 0.05m, 1_000m);

        margin.CollateralValue.ShouldBe(475m);
        margin.PledgeToKeep.ShouldBe(1_052.631579m);
        margin.TokensMissing.ShouldBe(552.631579m);
        margin.IsMeasured.ShouldBeTrue();
        (margin with { Pledged = 2_000m }).TokensMissing.ShouldBe(0m);
    }

    [Fact]
    public void A_margin_that_is_not_measured_says_nothing_of_what_is_missing()
    {
        var margin = new ClientMargin("client", 500m, 0.05m, null);

        (margin.IsMeasured, margin.PledgeToKeep, margin.TokensMissing).ShouldBe((false, null, null));
    }

    [Fact]
    public void A_call_is_overdue_an_hour_later_unless_it_was_met()
    {
        var calledAt = new DateTimeOffset(2026, 12, 27, 3, 0, 0, TimeSpan.Zero);
        var call = new MarginCall("client", 10m, calledAt);

        call.DueAt.ShouldBe(calledAt.AddHours(1));
        call.IsOverdueAt(calledAt.AddHours(1).AddTicks(-1)).ShouldBeFalse();
        call.IsOverdueAt(calledAt.AddHours(1)).ShouldBeTrue();
        (call with { MetAt = calledAt.AddHours(2) }).IsOverdueAt(calledAt.AddHours(3)).ShouldBeFalse();
    }
}
