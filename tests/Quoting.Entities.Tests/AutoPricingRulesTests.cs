namespace Quoting.Entities.Tests;

public sealed class AutoPricingRulesTests
{
    private static readonly AutoPricingRules Rules = new(
    [
        new AutoPricingRule(null, 0, 2, 0),
        new AutoPricingRule(null, 100, 4, 0),
        new AutoPricingRule("ETH", 0, 3, -1),
        new AutoPricingRule("eth", 50, 6, 1),
        new AutoPricingRule("SOL", 0, 0, 0),
    ]);

    [Fact]
    public void A_request_is_priced_by_the_rule_of_its_underlying_for_the_largest_size_it_reaches()
    {
        Rules.PricingFor("ETH", 10).ShouldBe(new AutomaticPricing(3, -1));
        Rules.PricingFor("ETH", 50).ShouldBe(new AutomaticPricing(6, 1));
    }

    [Fact]
    public void Without_a_rule_of_its_underlying_a_request_takes_the_rule_for_every_underlying_then_the_default()
    {
        Rules.PricingFor("BTC", 10).ShouldBe(new AutomaticPricing(2, 0));
        Rules.PricingFor("BTC", 150).ShouldBe(new AutomaticPricing(4, 0));
        AutoPricingRules.None.PricingFor("BTC", 10).ShouldBe(AutomaticPricing.Default);
    }

    [Fact]
    public void An_invalid_rule_is_never_applied()
    {
        Rules.PricingFor("SOL", 10).ShouldBe(new AutomaticPricing(2, 0));
        new AutoPricingRule("SOL", 0, 2, 0).Covers("SOL", -1).ShouldBeFalse();
    }
}
