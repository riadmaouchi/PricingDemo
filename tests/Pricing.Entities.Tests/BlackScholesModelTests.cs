using FsCheck.Xunit;

namespace Pricing.Entities.Tests;

public sealed class BlackScholesModelTests
{
    private static readonly UnderlyingMarket HullTextbookMarket = new(Spot: 42, Volatility: 0.2, RiskFreeRate: 0.1, DividendYield: 0);

    [Fact]
    public void Call_theoretical_value_matches_the_hull_textbook_example() =>
        BlackScholesModel.Value(HullTextbookMarket, OptionRight.Call, 40, 0.5).TheoreticalValue.ShouldBe(4.7594, 1e-4);

    [Fact]
    public void Put_theoretical_value_matches_the_hull_textbook_example() =>
        BlackScholesModel.Value(HullTextbookMarket, OptionRight.Put, 40, 0.5).TheoreticalValue.ShouldBe(0.8086, 1e-4);

    [Fact]
    public void Call_greeks_match_closed_form_reference_values()
    {
        var valuation = BlackScholesModel.Value(HullTextbookMarket, OptionRight.Call, 40, 0.5);

        valuation.Delta.ShouldBe(0.779131, 1e-6);
        valuation.Gamma.ShouldBe(0.049963, 1e-6);
        valuation.Vega.ShouldBe(8.813415, 1e-6);
        valuation.Theta.ShouldBe(-4.559092, 1e-6);
        valuation.Rho.ShouldBe(13.982046, 1e-6);
    }

    [Fact]
    public void Put_greeks_with_a_dividend_yield_match_closed_form_reference_values()
    {
        var market = new UnderlyingMarket(Spot: 100, Volatility: 0.25, RiskFreeRate: 0.05, DividendYield: 0.02);

        var valuation = BlackScholesModel.Value(market, OptionRight.Put, 95, 0.75);

        valuation.TheoreticalValue.ShouldBe(5.1553234347, 1e-9);
        valuation.Delta.ShouldBe(-0.3218197554, 1e-9);
        valuation.Theta.ShouldBe(-3.9051571371, 1e-9);
        valuation.Rho.ShouldBe(-28.0029742336, 1e-9);
    }

    [Fact]
    public void Call_theta_and_rho_with_a_dividend_yield_match_closed_form_reference_values()
    {
        var market = new UnderlyingMarket(Spot: 100, Volatility: 0.25, RiskFreeRate: 0.05, DividendYield: 0.02);

        var valuation = BlackScholesModel.Value(market, OptionRight.Call, 95, 0.75);

        valuation.Theta.ShouldBe(-6.5101067421, 1e-9);
        valuation.Rho.ShouldBe(40.6246280290, 1e-9);
    }

    [Theory]
    [InlineData(OptionRight.Call)]
    [InlineData(OptionRight.Put)]
    public void Option_expiring_exactly_at_the_money_is_worthless_with_zero_delta(OptionRight right) =>
        BlackScholesModel.Value(HullTextbookMarket, right, HullTextbookMarket.Spot, 0).ShouldBe(new OptionValuation(0, 0, 0, 0, 0, 0));

    [Fact]
    public void Expired_call_is_worth_its_intrinsic_value_with_full_delta()
    {
        var valuation = BlackScholesModel.Value(HullTextbookMarket, OptionRight.Call, 40, 0);

        valuation.ShouldBe(new OptionValuation(2, 1, 0, 0, 0, 0));
    }

    [Fact]
    public void Expired_out_of_the_money_put_is_worthless()
    {
        var valuation = BlackScholesModel.Value(HullTextbookMarket, OptionRight.Put, 40, -0.1);

        valuation.ShouldBe(new OptionValuation(0, 0, 0, 0, 0, 0));
    }

    [Fact]
    public void Expired_in_the_money_put_is_worth_its_intrinsic_value_with_negative_full_delta()
    {
        var valuation = BlackScholesModel.Value(HullTextbookMarket, OptionRight.Put, 50, 0);

        valuation.ShouldBe(new OptionValuation(8, -1, 0, 0, 0, 0));
    }

    [Property(Arbitrary = [typeof(PricingScenarioArbitrary)])]
    public bool Put_call_parity_holds(PricingScenario scenario)
    {
        var call = BlackScholesModel.Value(scenario.Market, OptionRight.Call, scenario.Strike, scenario.YearsToExpiry);
        var put = BlackScholesModel.Value(scenario.Market, OptionRight.Put, scenario.Strike, scenario.YearsToExpiry);
        var parityGap = call.TheoreticalValue - put.TheoreticalValue - (scenario.DiscountedSpot - scenario.DiscountedStrike);
        return Math.Abs(parityGap) <= 1e-9 * scenario.Spot;
    }

    [Property(Arbitrary = [typeof(PricingScenarioArbitrary)])]
    public bool Call_value_stays_within_arbitrage_bounds(PricingScenario scenario)
    {
        var call = BlackScholesModel.Value(scenario.Market, OptionRight.Call, scenario.Strike, scenario.YearsToExpiry).TheoreticalValue;
        var lowerBound = Math.Max(scenario.DiscountedSpot - scenario.DiscountedStrike, 0);
        var tolerance = 1e-9 * scenario.Spot;
        return call >= lowerBound - tolerance && call <= scenario.DiscountedSpot + tolerance;
    }

    [Property(Arbitrary = [typeof(PricingScenarioArbitrary)])]
    public bool Call_delta_minus_put_delta_equals_the_dividend_discount_factor(PricingScenario scenario)
    {
        var call = BlackScholesModel.Value(scenario.Market, OptionRight.Call, scenario.Strike, scenario.YearsToExpiry);
        var put = BlackScholesModel.Value(scenario.Market, OptionRight.Put, scenario.Strike, scenario.YearsToExpiry);
        return Math.Abs(call.Delta - put.Delta - Math.Exp(-scenario.DividendYield * scenario.YearsToExpiry)) < 1e-12;
    }

    [Property(Arbitrary = [typeof(PricingScenarioArbitrary)])]
    public bool Call_and_put_share_gamma_and_vega(PricingScenario scenario)
    {
        var call = BlackScholesModel.Value(scenario.Market, OptionRight.Call, scenario.Strike, scenario.YearsToExpiry);
        var put = BlackScholesModel.Value(scenario.Market, OptionRight.Put, scenario.Strike, scenario.YearsToExpiry);
        return call.Gamma == put.Gamma && call.Vega == put.Vega && call.Gamma >= 0 && call.Vega >= 0;
    }

    [Property(Arbitrary = [typeof(PricingScenarioArbitrary)])]
    public bool Delta_matches_the_central_finite_difference_of_the_theoretical_value(PricingScenario scenario)
    {
        var bump = scenario.Spot * 1e-4;
        var valuation = BlackScholesModel.Value(scenario.Market, OptionRight.Call, scenario.Strike, scenario.YearsToExpiry);
        var bumpedUp = BlackScholesModel.Value(scenario.MarketWithSpot(scenario.Spot + bump), OptionRight.Call, scenario.Strike, scenario.YearsToExpiry);
        var bumpedDown = BlackScholesModel.Value(scenario.MarketWithSpot(scenario.Spot - bump), OptionRight.Call, scenario.Strike, scenario.YearsToExpiry);
        var finiteDifferenceDelta = (bumpedUp.TheoreticalValue - bumpedDown.TheoreticalValue) / (2 * bump);
        return Math.Abs(valuation.Delta - finiteDifferenceDelta) < 1e-5;
    }

    [Property(Arbitrary = [typeof(PricingScenarioArbitrary)])]
    public bool Theta_matches_the_time_decay_of_the_theoretical_value(PricingScenario scenario)
    {
        const double timeBump = 1e-5;
        return Enum.GetValues<OptionRight>().All(right =>
        {
            var valuation = BlackScholesModel.Value(scenario.Market, right, scenario.Strike, scenario.YearsToExpiry);
            var longer = BlackScholesModel.Value(scenario.Market, right, scenario.Strike, scenario.YearsToExpiry + timeBump);
            var shorter = BlackScholesModel.Value(scenario.Market, right, scenario.Strike, scenario.YearsToExpiry - timeBump);
            var finiteDifferenceTheta = -(longer.TheoreticalValue - shorter.TheoreticalValue) / (2 * timeBump);
            return Math.Abs(valuation.Theta - finiteDifferenceTheta) <= 1e-4 * Math.Max(1, Math.Abs(valuation.Theta));
        });
    }

    [Property(Arbitrary = [typeof(PricingScenarioArbitrary)])]
    public bool Rho_matches_the_rate_sensitivity_of_the_theoretical_value(PricingScenario scenario)
    {
        const double rateBump = 1e-6;
        return Enum.GetValues<OptionRight>().All(right =>
        {
            var valuation = BlackScholesModel.Value(scenario.Market, right, scenario.Strike, scenario.YearsToExpiry);
            var higher = BlackScholesModel.Value(scenario.Market with { RiskFreeRate = scenario.RiskFreeRate + rateBump }, right, scenario.Strike, scenario.YearsToExpiry);
            var lower = BlackScholesModel.Value(scenario.Market with { RiskFreeRate = scenario.RiskFreeRate - rateBump }, right, scenario.Strike, scenario.YearsToExpiry);
            var finiteDifferenceRho = (higher.TheoreticalValue - lower.TheoreticalValue) / (2 * rateBump);
            return Math.Abs(valuation.Rho - finiteDifferenceRho) <= 1e-4 * Math.Max(1, Math.Abs(valuation.Rho));
        });
    }

    [Property(Arbitrary = [typeof(PricingScenarioArbitrary)])]
    public bool Vega_matches_the_central_finite_difference_of_the_theoretical_value(PricingScenario scenario)
    {
        const double volatilityBump = 1e-5;
        var valuation = BlackScholesModel.Value(scenario.Market, OptionRight.Put, scenario.Strike, scenario.YearsToExpiry);
        var bumpedUp = BlackScholesModel.Value(scenario.MarketWithVolatility(scenario.Volatility + volatilityBump), OptionRight.Put, scenario.Strike, scenario.YearsToExpiry);
        var bumpedDown = BlackScholesModel.Value(scenario.MarketWithVolatility(scenario.Volatility - volatilityBump), OptionRight.Put, scenario.Strike, scenario.YearsToExpiry);
        var finiteDifferenceVega = (bumpedUp.TheoreticalValue - bumpedDown.TheoreticalValue) / (2 * volatilityBump);
        return Math.Abs(valuation.Vega - finiteDifferenceVega) <= 1e-4 * Math.Max(1, valuation.Vega);
    }
}
