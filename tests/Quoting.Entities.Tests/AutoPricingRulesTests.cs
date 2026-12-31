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
    public void A_client_of_a_tier_is_priced_by_the_rule_of_its_tier_first_and_other_clients_never_by_it()
    {
        var rules = new AutoPricingRules(
        [
            new AutoPricingRule("BTC", 0, 3, 0),
            new AutoPricingRule(null, 0, 1, 0, ClientTier: "Gold"),
            new AutoPricingRule("BTC", 50, 2, 1, ClientTier: "gold"),
        ]);

        rules.PricingFor("BTC", 10, clientTier: "Gold").ShouldBe(new AutomaticPricing(1, 0));
        rules.PricingFor("BTC", 60, clientTier: "Gold").ShouldBe(new AutomaticPricing(2, 1));
        rules.PricingFor("BTC", 60, clientTier: "Silver").ShouldBe(new AutomaticPricing(3, 0));
        rules.PricingFor("BTC", 60).ShouldBe(new AutomaticPricing(3, 0));
    }

    [Theory]
    [InlineData("Gold", true)]
    [InlineData(null, true)]
    [InlineData("", false)]
    [InlineData(" Gold", false)]
    [InlineData("A tier name that is far longer than thirty-two characters", false)]
    public void A_tier_is_named_by_a_short_trimmed_text(string? tier, bool isValid)
    {
        ClientTiers.IsTierName(tier).ShouldBe(isValid);
        new AutoPricingRule(null, 0, 2, 0, ClientTier: tier).IsValid.ShouldBe(isValid);
    }

    [Fact]
    public void A_client_is_placed_in_a_tier_and_taken_out_of_it()
    {
        var tiers = ClientTiers.None.With("client-1", "Gold").With("client-2", "Silver");

        (tiers.TierOf("client-1"), tiers.TierOf("client-2"), tiers.TierOf("client-3")).ShouldBe(("Gold", "Silver", null));
        tiers.With("client-1", null).TierOf("client-1").ShouldBeNull();
        tiers.IsValid.ShouldBeTrue();
        new ClientTiers(new Dictionary<string, string> { [""] = "Gold" }).IsValid.ShouldBeFalse();
        new ClientTiers(new Dictionary<string, string> { ["client-1"] = " Gold" }).IsValid.ShouldBeFalse();
        new ClientTiers(Enumerable.Range(0, ClientTiers.MaximumClients + 1).ToDictionary(index => $"client-{index}", _ => "Gold")).IsValid.ShouldBeFalse();
        ClientTiers.None.TierByClient.ShouldBeEmpty();
    }

    [Fact]
    public void An_invalid_rule_is_never_applied()
    {
        Rules.PricingFor("SOL", 10).ShouldBe(new AutomaticPricing(2, 0));
        new AutoPricingRule("SOL", 0, 2, 0).Covers("SOL", -1).ShouldBeFalse();
    }

    [Theory]
    [InlineData(2, 0, 3, 3)]
    [InlineData(2, 2, 1, 3)]
    [InlineData(2, -2, 1, 3)]
    [InlineData(5, 1, 2, 5)]
    [InlineData(2, 1, 0, 2)]
    public void A_minimum_edge_widens_the_half_spread_so_neither_side_comes_closer_to_the_desk_fair(int halfSpread, int skew, int minimumEdge, int expectedHalfSpread)
    {
        var pricing = new AutoPricingRule(null, 0, halfSpread, skew, minimumEdge).Pricing;

        pricing.ShouldBe(new AutomaticPricing(expectedHalfSpread, skew));
        (pricing.HalfSpreadInTicks - Math.Abs(pricing.SkewInTicks)).ShouldBeGreaterThanOrEqualTo(minimumEdge);
    }

    [Theory]
    [InlineData(50, true)]
    [InlineData(-50, true)]
    [InlineData(51, false)]
    [InlineData(-51, false)]
    [InlineData(int.MaxValue, false)]
    [InlineData(int.MinValue, false)]
    public void A_skew_stays_within_fifty_ticks_on_either_side(int skew, bool isValid)
    {
        new AutomaticPricing(1, skew).IsValid.ShouldBe(isValid);
        new AutoPricingRules([new AutoPricingRule(null, 0, 1, skew)]).IsValid.ShouldBe(isValid);
    }

    [Fact]
    public void A_minimum_edge_alone_makes_a_rule_with_no_half_spread_valid()
    {
        new AutoPricingRules([new AutoPricingRule("SOL", 0, 0, 0, MinimumEdgeInTicks: 2)]).PricingFor("SOL", 1).ShouldBe(new AutomaticPricing(2, 0));
    }

    [Fact]
    public void A_rule_for_a_delta_band_prices_only_options_whose_delta_falls_in_it_and_wins_over_the_rule_of_the_underlying()
    {
        var rules = new AutoPricingRules(
        [
            new AutoPricingRule("BTC", 0, 2, 0),
            new AutoPricingRule("BTC", 0, 6, 1, MinimumAbsoluteDelta: 0.4, MaximumAbsoluteDelta: 0.6),
            new AutoPricingRule("BTC", 0, 4, -1, MaximumAbsoluteDelta: 0.1),
        ]);

        rules.PricingFor("BTC", 1).ShouldBe(new AutomaticPricing(2, 0));
        rules.PricingFor("BTC", 1, 0.5).ShouldBe(new AutomaticPricing(6, 1));
        rules.PricingFor("BTC", 1, 0.4).ShouldBe(new AutomaticPricing(6, 1));
        rules.PricingFor("BTC", 1, 0.6).ShouldBe(new AutomaticPricing(6, 1));
        rules.PricingFor("BTC", 1, 0.05).ShouldBe(new AutomaticPricing(4, -1));
        rules.PricingFor("BTC", 1, 0.3).ShouldBe(new AutomaticPricing(2, 0));
        rules.PricingFor("BTC", 1, double.NaN).ShouldBe(new AutomaticPricing(2, 0));
    }

    [Theory]
    [InlineData(-1, 2, 0, 0, null, null)]
    [InlineData(0, 0, 0, 0, null, null)]
    [InlineData(0, 2, 0, -1, null, null)]
    [InlineData(0, 2, 0, 0, -0.1, null)]
    [InlineData(0, 2, 0, 0, null, 1.1)]
    [InlineData(0, 2, 0, 0, 0.6, 0.4)]
    [InlineData(0, 2, 60, 0, null, null)]
    public void A_rule_a_trader_could_not_mean_is_invalid(int minimumQuantity, int halfSpread, int skew, int minimumEdge, double? minimumDelta, double? maximumDelta)
    {
        var rule = new AutoPricingRule("BTC", minimumQuantity, halfSpread, skew, minimumEdge, minimumDelta, maximumDelta);

        rule.IsValid.ShouldBeFalse();
        new AutoPricingRules([rule]).IsValid.ShouldBeFalse();
    }

    [Fact]
    public void Rules_within_their_bounds_and_not_too_many_are_valid()
    {
        new AutoPricingRule(null, 0, 1, 0, 0, 0, 1).IsValid.ShouldBeTrue();
        new AutoPricingRule("  ", 0, 1, 0).IsValid.ShouldBeFalse();
        new AutoPricingRules([.. Enumerable.Repeat(new AutoPricingRule(null, 0, 1, 0), AutoPricingRules.MaximumRules)]).IsValid.ShouldBeTrue();
        new AutoPricingRules([.. Enumerable.Repeat(new AutoPricingRule(null, 0, 1, 0), AutoPricingRules.MaximumRules + 1)]).IsValid.ShouldBeFalse();
    }
}
