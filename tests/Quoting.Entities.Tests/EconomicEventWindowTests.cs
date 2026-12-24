namespace Quoting.Entities.Tests;

public sealed class EconomicEventWindowTests
{
    private static readonly DateTimeOffset Release = new(2027, 1, 13, 13, 30, 0, TimeSpan.Zero);

    private static readonly AutoPricingRule Rule = new("BTC", 0m, HalfSpreadInTicks: 2, SkewInTicks: 1, EventWideningInTicks: 5);

    [Theory]
    [InlineData(-601, false)]
    [InlineData(-600, true)]
    [InlineData(0, true)]
    [InlineData(299, true)]
    [InlineData(300, false)]
    public void An_event_is_around_from_its_minutes_before_until_its_minutes_after(int secondsFromTheRelease, bool isAround)
    {
        var window = new EconomicEventWindow(TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(5));

        window.Holds([Release.AddDays(-1), Release], Release.AddSeconds(secondsFromTheRelease)).ShouldBe(isAround);
        window.Holds([], Release).ShouldBeFalse();
    }

    [Fact]
    public void A_window_is_at_most_two_hours_on_each_side()
    {
        EconomicEventWindow.Default.IsValid.ShouldBeTrue();
        new EconomicEventWindow(EconomicEventWindow.Longest, TimeSpan.Zero).IsValid.ShouldBeTrue();
        new EconomicEventWindow(TimeSpan.Zero, EconomicEventWindow.Longest).IsValid.ShouldBeTrue();
        new EconomicEventWindow(EconomicEventWindow.Longest + TimeSpan.FromTicks(1), TimeSpan.Zero).IsValid.ShouldBeFalse();
        new EconomicEventWindow(TimeSpan.Zero, EconomicEventWindow.Longest + TimeSpan.FromTicks(1)).IsValid.ShouldBeFalse();
        new EconomicEventWindow(TimeSpan.FromTicks(-1), TimeSpan.Zero).IsValid.ShouldBeFalse();
        new EconomicEventWindow(TimeSpan.Zero, TimeSpan.FromTicks(-1)).IsValid.ShouldBeFalse();
    }

    [Fact]
    public void A_rule_widens_both_sides_around_an_event_and_keeps_its_skew()
    {
        var rules = new AutoPricingRules([Rule]);

        rules.PricingFor("BTC", 1m, isAroundAnEvent: true).ShouldBe(new AutomaticPricing(7, 1));
        rules.PricingFor("BTC", 1m).ShouldBe(new AutomaticPricing(2, 1));
    }

    [Fact]
    public void No_event_changes_the_price_of_a_rule_that_did_not_ask_for_it()
    {
        var rules = new AutoPricingRules([Rule with { EventWideningInTicks = 0 }]);

        rules.PricingFor("BTC", 1m, isAroundAnEvent: true).ShouldBe(rules.PricingFor("BTC", 1m));
        rules.PricingFor("ETH", 1m, isAroundAnEvent: true).ShouldBe(AutomaticPricing.Default);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(50, true)]
    [InlineData(51, false)]
    [InlineData(-1, false)]
    public void A_widening_is_between_nothing_and_fifty_ticks(int ticks, bool isValid) =>
        (Rule with { EventWideningInTicks = ticks }).IsValid.ShouldBe(isValid);
}
