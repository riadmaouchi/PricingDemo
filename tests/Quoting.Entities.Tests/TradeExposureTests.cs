namespace Quoting.Entities.Tests;

public sealed class TradeExposureTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 12, 15, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Christmas = new(2026, 12, 25);
    private static readonly QuotedOption Call60 = new(Guid.NewGuid(), "BTC", Christmas, 60_000m, QuotedRight.Call);
    private static readonly QuotedOption Call65 = new(Guid.NewGuid(), "BTC", Christmas, 65_000m, QuotedRight.Call);

    private static OptionPricingInputs Valued(double theoreticalValue, double vega) =>
        new(theoreticalValue, 5m, ScreenMarket.None, new PricingConditions(0.5, vega, 60_400, 60_000, 1, "Smile", "PutCallParity"));

    [Fact]
    public void A_single_option_exposes_its_contracts_premium_notional_and_vega_per_point_for_its_quantity()
    {
        var stream = new QuoteStream(Guid.NewGuid(), "client-1", Call60, 3m, Now, TimeSpan.FromMinutes(2), TimeSpan.FromSeconds(2));
        stream.Reprice(Valued(3_600, 6_000), Now);

        stream.ExposureAt(3_605m).ShouldBe(new TradeExposure(3m, 10_815m, 10_800m, 180_000m, 180m));
    }

    [Fact]
    public void A_contract_of_a_hundred_units_exposes_a_hundred_times_the_money_but_counts_as_one_contract()
    {
        var stream = new QuoteStream(Guid.NewGuid(), "client-1", Call60, 3m, Now, TimeSpan.FromMinutes(2), TimeSpan.FromSeconds(2)) { ContractMultiplier = 100m };
        stream.Reprice(Valued(3_600, 6_000), Now);

        stream.ExposureAt(3_605m).ShouldBe(new TradeExposure(3m, 1_081_500m, 1_080_000m, 18_000_000m, 18_000m));
        stream.ExposureAt(3_605m, 1m).ShouldBe(new TradeExposure(1m, 360_500m, 360_000m, 6_000_000m, 6_000m));
    }

    [Fact]
    public void A_zero_cost_ratio_spread_exposes_the_gross_premium_and_the_contracts_of_every_leg()
    {
        var spread = QuotedStrategy.Of("Ratio spread", [new StrategyLeg(Call60, 1, ClientSide.Buy), new StrategyLeg(Call65, 2, ClientSide.Sell)]);
        var stream = new QuoteStream(Guid.NewGuid(), "client-1", spread, 10m, Now, TimeSpan.FromMinutes(2), TimeSpan.FromSeconds(2));
        stream.Reprice(new Dictionary<Guid, OptionPricingInputs> { [Call60.OptionId] = Valued(3_000, 6_000), [Call65.OptionId] = Valued(1_500, 5_000) }, Now);

        var exposure = stream.ExposureAt(0m);

        exposure.ShouldBe(new TradeExposure(30m, 0m, 60_000m, 1_800_000m, 1_600m));
    }

    [Fact]
    public void A_leg_without_a_valuation_adds_its_contracts_and_nothing_else()
    {
        var stream = new QuoteStream(Guid.NewGuid(), "client-1", Call60, 2m, Now, TimeSpan.FromMinutes(2), TimeSpan.FromSeconds(2));

        stream.ExposureAt(-100m).ShouldBe(new TradeExposure(2m, 200m, 0m, 0m, 0m));
    }
}
