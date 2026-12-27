namespace Pricing.Entities.Tests;

public sealed class OptionEdgeTests
{
    private static OptionMarketQuote Quoted(double bid, double ask) => new(bid, ask, 0.5, 2, 3);

    [Fact]
    public void An_offer_below_the_fair_value_is_an_edge_to_buy() =>
        OptionEdge.BestOf(Quoted(90, 100), 110, 5).ShouldBe(new OptionEdge(EdgeAction.Buy, 100, 3, 10, 2));

    [Fact]
    public void A_bid_above_the_fair_value_is_an_edge_to_sell() =>
        OptionEdge.BestOf(Quoted(90, 100), 75, 5).ShouldBe(new OptionEdge(EdgeAction.Sell, 90, 2, 15, 3));

    [Theory]
    [InlineData(93, EdgeAction.Sell, -3)]
    [InlineData(97, EdgeAction.Buy, -3)]
    [InlineData(95, EdgeAction.Buy, -5)]
    public void Inside_the_spread_the_edge_is_negative_and_told_from_the_closer_side(double fairValue, EdgeAction action, double inDollars)
    {
        var edge = OptionEdge.BestOf(Quoted(90, 100), fairValue, 5).ShouldNotBeNull();

        (edge.Action, edge.InDollars).ShouldBe((action, inDollars));
        edge.ReachesThreshold(-100).ShouldBeFalse();
    }

    [Fact]
    public void A_side_nobody_quotes_leaves_the_edge_to_the_other_one()
    {
        OptionEdge.BestOf(Quoted(double.NaN, 100), 50, 5).ShouldNotBeNull().Action.ShouldBe(EdgeAction.Buy);
        OptionEdge.BestOf(Quoted(90, double.NaN), 200, 5).ShouldNotBeNull().Action.ShouldBe(EdgeAction.Sell);
        OptionEdge.BestOf(Quoted(0, 100), 50, 5).ShouldNotBeNull().Action.ShouldBe(EdgeAction.Buy);
        OptionEdge.BestOf(Quoted(90, 0), 200, 5).ShouldNotBeNull().Action.ShouldBe(EdgeAction.Sell);
    }

    [Theory]
    [InlineData(double.NaN, double.NaN, 100, 5)]
    [InlineData(100, 90, 120, 5)]
    [InlineData(100, 100, 120, 5)]
    [InlineData(90, 100, 0, 5)]
    [InlineData(90, 100, double.NaN, 5)]
    [InlineData(90, 100, 120, 0)]
    [InlineData(90, 100, 120, double.NaN)]
    public void No_edge_without_a_market_a_value_and_a_tick_or_on_a_crossed_market(double bid, double ask, double fairValue, double tickSize) =>
        OptionEdge.BestOf(Quoted(bid, ask), fairValue, tickSize).ShouldBeNull();

    [Theory]
    [InlineData(10, 2, 2, true)]
    [InlineData(10, 2, 2.1, false)]
    [InlineData(0, 0, 0, false)]
    public void An_edge_counts_from_the_threshold_and_only_when_it_earns_something(double inDollars, double inTicks, double threshold, bool reaches) =>
        new OptionEdge(EdgeAction.Buy, 100, 1, inDollars, inTicks).ReachesThreshold(threshold).ShouldBe(reaches);
}
