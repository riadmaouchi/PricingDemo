namespace Quoting.Entities.Tests;

public sealed class UncalibratedVolatilityTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 12, 15, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Christmas = new(2026, 12, 25);
    private static readonly QuotedOption Call60 = new(Guid.NewGuid(), "BTC", Christmas, 60_000m, QuotedRight.Call);
    private static readonly QuotedOption Call65 = new(Guid.NewGuid(), "BTC", Christmas, 65_000m, QuotedRight.Call);

    private static OptionPricingInputs Valued(double theoreticalValue, double vega, string source) =>
        new(theoreticalValue, 5m, ScreenMarket.None, new PricingConditions(0.5, vega, 60_000, 60_000, 1, source, "PutCallParity"));

    private static QuoteStream Single() => new(Guid.NewGuid(), "client-1", Call60, 1m, Now, TimeSpan.FromMinutes(2), TimeSpan.FromSeconds(2));

    [Fact]
    public void An_option_valued_on_its_smile_keeps_the_automatic_spread()
    {
        var stream = Single();

        var quote = stream.Reprice(Valued(3_600, 60, "Smile"), Now).ShouldNotBeNull();

        (quote.Bid, quote.Ask).ShouldBe((3_595m, 3_605m));
        stream.UncalibratedVolatilityTicks().ShouldBe(0);
    }

    [Fact]
    public void An_option_valued_without_a_smile_is_widened_by_five_volatility_points_of_its_vega_on_each_side()
    {
        var stream = Single();

        var quote = stream.Reprice(Valued(3_600, 6_000, PackageMarket.VolatilityFromTheCalibration), Now).ShouldNotBeNull();

        stream.UncalibratedVolatilityTicks().ShouldBe(60);
        (quote.Bid, quote.Ask).ShouldBe((3_600m - (61 * 5m), 3_600m + (61 * 5m)));
    }

    [Fact]
    public void A_vega_worth_part_of_a_tick_widens_by_a_whole_tick()
    {
        var stream = Single();

        stream.Reprice(Valued(3_600, 10, PackageMarket.VolatilityFromTheCalibration), Now);

        stream.UncalibratedVolatilityTicks().ShouldBe(1);
    }

    [Fact]
    public void A_package_is_widened_by_the_vega_of_its_uncalibrated_legs_only_weighted_by_their_ratios()
    {
        var spread = QuotedStrategy.Of("Ratio spread", [new StrategyLeg(Call60, 1, ClientSide.Buy), new StrategyLeg(Call65, 2, ClientSide.Sell)]);
        var stream = new QuoteStream(Guid.NewGuid(), "client-1", spread, 1m, Now, TimeSpan.FromMinutes(2), TimeSpan.FromSeconds(2));

        stream.Reprice(new Dictionary<Guid, OptionPricingInputs>
        {
            [Call60.OptionId] = Valued(3_600, 6_000, "Smile"),
            [Call65.OptionId] = Valued(1_500, -4_000, PackageMarket.VolatilityFromTheCalibration),
        }, Now);

        stream.UncalibratedVolatilityTicks().ShouldBe(80);
    }

    [Fact]
    public void A_leg_without_a_known_vega_or_a_stream_without_a_tick_is_not_widened()
    {
        var stream = Single();
        stream.UncalibratedVolatilityTicks().ShouldBe(0);

        stream.Reprice(Valued(3_600, double.NaN, PackageMarket.VolatilityFromTheCalibration), Now);

        stream.UncalibratedVolatilityTicks().ShouldBe(0);
    }
}
