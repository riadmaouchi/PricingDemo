namespace Quoting.Entities.Tests;

public sealed class InventoryLeanTests
{
    private const decimal Limit = 5_000_000m;

    [Theory]
    [InlineData(2_500_000, 0.5, -3)]
    [InlineData(2_500_000, -0.4, 3)]
    [InlineData(-2_500_000, 0.5, 3)]
    [InlineData(-2_500_000, -0.4, -3)]
    [InlineData(9_000_000, 0.5, -5)]
    [InlineData(-9_000_000, 0.5, 5)]
    [InlineData(0, 0.5, 0)]
    public void A_desk_long_delta_lowers_calls_and_raises_puts_in_proportion_to_its_limit_never_beyond_the_maximum(
        double deskDollarDelta, double optionDelta, int expectedTicks)
    {
        InventoryLean.TicksFor(5, new DeskInventory((decimal)deskDollarDelta, Limit, optionDelta)).ShouldBe(expectedTicks);
    }

    [Fact]
    public void No_maximum_no_limit_no_known_delta_or_no_inventory_lean_nothing()
    {
        var inventory = new DeskInventory(2_500_000m, Limit, 0.5);

        InventoryLean.TicksFor(0, inventory).ShouldBe(0);
        InventoryLean.TicksFor(5, null).ShouldBe(0);
        InventoryLean.TicksFor(5, inventory with { DollarDeltaLimit = 0m }).ShouldBe(0);
        InventoryLean.TicksFor(5, inventory with { OptionDelta = double.NaN }).ShouldBe(0);
        InventoryLean.TicksFor(5, inventory with { OptionDelta = 0 }).ShouldBe(0);
    }

    [Fact]
    public void A_rule_with_a_maximum_leans_its_skew_and_widens_its_half_spread_to_keep_its_minimum_edge()
    {
        var rule = new AutoPricingRule("BTC", 0m, HalfSpreadInTicks: 2, SkewInTicks: 1, MinimumEdgeInTicks: 1, MaximumInventorySkewInTicks: 6);
        var rules = new AutoPricingRules([rule]);

        var leaning = rules.PricingFor("BTC", 1m, inventory: new DeskInventory(Limit, Limit, 0.5));

        leaning.ShouldBe(new AutomaticPricing(HalfSpreadInTicks: 6, SkewInTicks: -5));
        rules.PricingFor("BTC", 1m).ShouldBe(new AutomaticPricing(2, 1));
        (rule with { MaximumInventorySkewInTicks = 0 }).PricingLeaningAgainst(new DeskInventory(Limit, Limit, 0.5)).ShouldBe(new AutomaticPricing(2, 1));
    }

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, true)]
    [InlineData(InventoryLean.MaximumTicks, true)]
    [InlineData(InventoryLean.MaximumTicks + 1, false)]
    public void A_rule_leans_by_at_most_twenty_ticks(int maximum, bool isValid)
    {
        new AutoPricingRule(null, 0m, 1, 0, MaximumInventorySkewInTicks: maximum).IsValid.ShouldBe(isValid);
    }
}
