using FsCheck.Xunit;

namespace Pricing.Entities.Tests;

public sealed class ImpliedVolatilityTests
{
    private static readonly UnderlyingMarket HullTextbookMarket = new(Spot: 42, Volatility: 0.2, RiskFreeRate: 0.1, DividendYield: 0);

    [Fact]
    public void Recovers_the_volatility_of_the_hull_textbook_call() =>
        ImpliedVolatility.Solve(HullTextbookMarket, OptionRight.Call, 40, 0.5, 4.7594).ShouldBe(0.2, 1e-4);

    [Property(Arbitrary = [typeof(PricingScenarioArbitrary)])]
    public bool Recovers_a_volatility_that_reproduces_the_premium(PricingScenario scenario)
    {
        var premium = BlackScholesModel.Value(scenario.Market, OptionRight.Call, scenario.Strike, scenario.YearsToExpiry).TheoreticalValue;
        var vega = BlackScholesModel.Value(scenario.Market, OptionRight.Call, scenario.Strike, scenario.YearsToExpiry).Vega;
        if (premium < 1e-6 * scenario.Spot || vega < 1e-6 * scenario.Spot)
        {
            return true;
        }

        var implied = ImpliedVolatility.Solve(scenario.Market, OptionRight.Call, scenario.Strike, scenario.YearsToExpiry, premium);
        var repriced = BlackScholesModel.Value(scenario.Market with { Volatility = implied }, OptionRight.Call, scenario.Strike, scenario.YearsToExpiry).TheoreticalValue;
        var isVolatilityDetermined = vega >= 1e-3 * scenario.Spot;
        return Math.Abs(repriced - premium) < 1e-8 * scenario.Spot && (!isVolatilityDetermined || Math.Abs(implied - scenario.Volatility) < 1e-5);
    }

    [Fact]
    public void A_deep_in_the_money_call_of_low_volatility_is_solved_to_the_precision_of_its_premium()
    {
        var market = new UnderlyingMarket(22_848, 0.05, 0.1, 0);
        var premium = BlackScholesModel.Value(market, OptionRight.Call, 19_877.76, 1.9095890410958904).TheoreticalValue;

        var implied = ImpliedVolatility.Solve(market, OptionRight.Call, 19_877.76, 1.9095890410958904, premium);

        BlackScholesModel.Value(market with { Volatility = implied }, OptionRight.Call, 19_877.76, 1.9095890410958904).TheoreticalValue.ShouldBe(premium, 1e-4);
        implied.ShouldBe(0.05, 1e-3);
    }

    [Property(Arbitrary = [typeof(PricingScenarioArbitrary)])]
    public bool Implied_volatility_rises_with_the_premium(PricingScenario scenario)
    {
        var premium = BlackScholesModel.Value(scenario.Market, OptionRight.Put, scenario.Strike, scenario.YearsToExpiry).TheoreticalValue;
        var vega = BlackScholesModel.Value(scenario.Market, OptionRight.Put, scenario.Strike, scenario.YearsToExpiry).Vega;
        if (premium < 1e-4 * scenario.Spot || vega < 1e-4 * scenario.Spot)
        {
            return true;
        }

        var lower = ImpliedVolatility.Solve(scenario.Market, OptionRight.Put, scenario.Strike, scenario.YearsToExpiry, premium * 0.99);
        var higher = ImpliedVolatility.Solve(scenario.Market, OptionRight.Put, scenario.Strike, scenario.YearsToExpiry, premium * 1.01);
        return double.IsNaN(lower) || double.IsNaN(higher) || higher > lower;
    }

    [Fact]
    public void A_premium_below_the_discounted_intrinsic_value_has_no_implied_volatility() =>
        double.IsNaN(ImpliedVolatility.Solve(HullTextbookMarket, OptionRight.Call, 30, 0.5, 5.0)).ShouldBeTrue();

    [Fact]
    public void A_call_premium_above_the_spot_has_no_implied_volatility() =>
        double.IsNaN(ImpliedVolatility.Solve(HullTextbookMarket, OptionRight.Call, 40, 0.5, 43.0)).ShouldBeTrue();

    [Theory]
    [InlineData(0.0)]
    [InlineData(-1.0)]
    [InlineData(double.NaN)]
    public void A_missing_or_meaningless_premium_has_no_implied_volatility(double premium) =>
        double.IsNaN(ImpliedVolatility.Solve(HullTextbookMarket, OptionRight.Put, 40, 0.5, premium)).ShouldBeTrue();

    [Fact]
    public void An_option_at_its_expiry_has_no_implied_volatility_even_for_a_premium_inside_its_bounds() =>
        ImpliedVolatility.Solve(new UnderlyingMarket(100, 0.2, 0, 0), OptionRight.Call, 100, 0, 5).ShouldBe(double.NaN);

    [Fact]
    public void An_expired_option_has_no_implied_volatility() =>
        double.IsNaN(ImpliedVolatility.Solve(HullTextbookMarket, OptionRight.Call, 40, 0, 2.0)).ShouldBeTrue();
}

public sealed class OptionMarketQuoteTests
{
    [Fact]
    public void The_best_market_keeps_the_highest_bid_and_the_lowest_ask_across_venues()
    {
        var deribit = new OptionMarketQuote(BidPrice: 100, AskPrice: 110, MarkImpliedVolatility: 0.52);
        var okx = new OptionMarketQuote(BidPrice: 102, AskPrice: 112, MarkImpliedVolatility: double.NaN);

        deribit.BestWith(okx).ShouldBe(new OptionMarketQuote(102, 110, 0.52));
        OptionMarketQuote.Missing.BestWith(okx).ShouldBe(okx);
    }

    [Fact]
    public void A_one_sided_market_has_no_mid()
    {
        new OptionMarketQuote(100, double.NaN, double.NaN).MidPrice.ShouldBe(double.NaN);
        new OptionMarketQuote(100, 110, double.NaN).MidPrice.ShouldBe(105);
        OptionMarketQuote.Missing.IsQuoted.ShouldBeFalse();
    }

    private static readonly UnderlyingMarket CarryMarket = new(Spot: 100, Volatility: 0.3, RiskFreeRate: 0.05, DividendYield: 0.02);

    [Theory]
    [InlineData(0.0, 1.0, 100.0, 100.0)]
    [InlineData(double.NaN, 1.0, 100.0, 100.0)]
    [InlineData(10.0, 0.0, 100.0, 100.0)]
    [InlineData(10.0, 1.0, 0.0, 100.0)]
    [InlineData(10.0, 1.0, 100.0, 0.0)]
    public void Needs_a_premium_time_strike_and_spot(double premium, double years, double strike, double spot) =>
        double.IsNaN(ImpliedVolatility.Solve(CarryMarket with { Spot = spot }, OptionRight.Call, strike, years, premium)).ShouldBeTrue();

    [Fact]
    public void A_premium_on_the_no_arbitrage_bounds_has_no_volatility()
    {
        var discountedSpot = 100 * Math.Exp(-0.02);
        var discountedStrike = 80 * Math.Exp(-0.05);

        double.IsNaN(ImpliedVolatility.Solve(CarryMarket, OptionRight.Call, 80, 1, discountedSpot - discountedStrike)).ShouldBeTrue();
        double.IsNaN(ImpliedVolatility.Solve(CarryMarket, OptionRight.Call, 80, 1, discountedSpot)).ShouldBeTrue();
        double.IsNaN(ImpliedVolatility.Solve(CarryMarket, OptionRight.Put, 80, 1, discountedStrike)).ShouldBeTrue();
        double.IsNaN(ImpliedVolatility.Solve(CarryMarket, OptionRight.Put, 120, 1, (120 * Math.Exp(-0.05)) - discountedSpot)).ShouldBeTrue();
    }

    [Fact]
    public void A_premium_between_the_discounted_and_the_plain_intrinsic_value_has_a_volatility()
    {
        var discountedIntrinsic = (120 * Math.Exp(-0.05)) - (100 * Math.Exp(-0.02));
        var premium = discountedIntrinsic + 0.5;

        premium.ShouldBeLessThan(120 - 100);
        ImpliedVolatility.Solve(CarryMarket, OptionRight.Put, 120, 1, premium).ShouldBeGreaterThan(0);
    }

    [Fact]
    public void A_put_premium_above_the_discounted_spot_but_below_the_discounted_strike_has_a_volatility()
    {
        var premium = BlackScholesModel.Value(CarryMarket with { Volatility = 2.5 }, OptionRight.Put, 150, 1).TheoreticalValue;

        premium.ShouldBeGreaterThan(100 * Math.Exp(-0.02));
        ImpliedVolatility.Solve(CarryMarket, OptionRight.Put, 150, 1, premium).ShouldBe(2.5, 1e-7);
    }

    [Theory]
    [InlineData(0.05, 98.0, 0.25)]
    [InlineData(0.3, 100.0, 1.0)]
    [InlineData(1.2, 200.0, 0.1)]
    [InlineData(3.0, 100.0, 2.0)]
    [InlineData(0.15, 104.0, 0.05)]
    public void Reprices_the_premium_to_a_billionth(double volatility, double strike, double years)
    {
        foreach (var right in new[] { OptionRight.Call, OptionRight.Put })
        {
            var premium = BlackScholesModel.Value(CarryMarket with { Volatility = volatility }, right, strike, years).TheoreticalValue;

            foreach (var start in new[] { double.NaN, 0.0, 0.0001, 10.0, 25.0, volatility * 1.5 })
            {
                var implied = ImpliedVolatility.Solve(CarryMarket, right, strike, years, premium, start);
                var repriced = BlackScholesModel.Value(CarryMarket with { Volatility = implied }, right, strike, years).TheoreticalValue;
                Math.Abs(repriced - premium).ShouldBeLessThanOrEqualTo(1e-9 * Math.Max(1, premium), $"{right} {strike} {years} from {start}");
                implied.ShouldBe(volatility, 1e-6);
            }
        }
    }
}
