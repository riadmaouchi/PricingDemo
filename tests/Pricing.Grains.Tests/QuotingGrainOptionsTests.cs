using Quoting.Grains;

namespace Pricing.Grains.Tests;

public sealed class QuotingGrainOptionsTests
{
    [Fact]
    public void A_configured_rule_without_an_underlying_or_a_tier_applies_to_all_of_them_and_a_named_one_is_trimmed()
    {
        var options = new QuotingGrainOptions
        {
            AutoPricingRules =
            [
                new AutoPricingRuleSetting { UnderlyingSymbol = "  ", ClientTier = " " },
                new AutoPricingRuleSetting { UnderlyingSymbol = " BTC ", ClientTier = " Gold " },
            ],
        };

        options.EffectiveAutoPricingRules().Rules.Select(rule => (rule.UnderlyingSymbol, rule.ClientTier))
            .ShouldBe([(null, null), ("BTC", "Gold")]);
    }
}
