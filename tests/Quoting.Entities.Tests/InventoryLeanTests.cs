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

    private const decimal VegaLimit = 250_000m;

    [Theory]
    [InlineData(125_000, 900, -2)]
    [InlineData(-125_000, 900, 2)]
    [InlineData(400_000, 900, -4)]
    [InlineData(-400_000, -900, -4)]
    [InlineData(0, 900, 0)]
    public void A_desk_long_vega_lowers_the_price_of_what_it_sells_in_proportion_to_its_vega_limit(double netVega, double optionVega, int expectedTicks)
    {
        InventoryLean.VegaTicksFor(4, new DeskInventory(0m, Limit, 0.5, (decimal)netVega, VegaLimit, optionVega)).ShouldBe(expectedTicks);
    }

    [Fact]
    public void No_vega_maximum_no_vega_limit_or_no_known_vega_leans_nothing()
    {
        var inventory = new DeskInventory(0m, Limit, 0.5, 125_000m, VegaLimit, 900);

        InventoryLean.VegaTicksFor(0, inventory).ShouldBe(0);
        InventoryLean.VegaTicksFor(4, null).ShouldBe(0);
        InventoryLean.VegaTicksFor(4, inventory with { NetVegaLimit = 0m }).ShouldBe(0);
        InventoryLean.VegaTicksFor(4, inventory with { OptionVega = double.NaN }).ShouldBe(0);
        InventoryLean.VegaTicksFor(4, inventory with { OptionVega = 0 }).ShouldBe(0);
        InventoryLean.VegaTicksFor(4, new DeskInventory(0m, Limit, 0.5)).ShouldBe(0);
    }

    [Fact]
    public void A_rule_leans_against_the_delta_and_the_vega_together_never_beyond_the_largest_skew()
    {
        var rule = new AutoPricingRule("BTC", 0m, HalfSpreadInTicks: 2, SkewInTicks: 0, MaximumInventorySkewInTicks: 6, MaximumVegaSkewInTicks: 4);
        var longDeltaAndVega = new DeskInventory(Limit, Limit, 0.5, VegaLimit, VegaLimit, 900);

        rule.PricingLeaningAgainst(longDeltaAndVega).ShouldBe(new AutomaticPricing(HalfSpreadInTicks: 10, SkewInTicks: -10));
        rule.PricingLeaningAgainst(longDeltaAndVega with { NetVega = -VegaLimit }).ShouldBe(new AutomaticPricing(HalfSpreadInTicks: 2, SkewInTicks: -2));
        (rule with { SkewInTicks = -45 }).PricingLeaningAgainst(longDeltaAndVega).SkewInTicks.ShouldBe(-AutomaticPricing.MaximumSkewInTicks);
        (rule with { SkewInTicks = 45 }).PricingLeaningAgainst(longDeltaAndVega with { DollarDelta = -Limit, NetVega = -VegaLimit }).SkewInTicks.ShouldBe(AutomaticPricing.MaximumSkewInTicks);
    }

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, true)]
    [InlineData(InventoryLean.MaximumTicks, true)]
    [InlineData(InventoryLean.MaximumTicks + 1, false)]
    public void A_rule_leans_against_the_vega_by_at_most_twenty_ticks(int maximum, bool isValid)
    {
        new AutoPricingRule(null, 0m, 1, 0, MaximumVegaSkewInTicks: maximum).IsValid.ShouldBe(isValid);
    }
}
