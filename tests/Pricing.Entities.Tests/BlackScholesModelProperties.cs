using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using QLNet;

namespace Pricing.Entities.Tests;

public sealed class BlackScholesModelProperties
{
    private const double DaysPerYear = 365.0;

    public sealed record QuantLibCase(double Spot, double Strike, double Volatility, double RiskFreeRate, double DividendYield, int DaysToExpiry, OptionRight Right);

    public static class QuantLibCases
    {
        public static Arbitrary<QuantLibCase> Cases() =>
            (from spot in Gen.Choose(50, 150_000)
             from moneynessInPercent in Gen.Choose(50, 200)
             from volatilityInPercent in Gen.Choose(5, 250)
             from rateInBasisPoints in Gen.Choose(-100, 1_500)
             from dividendInBasisPoints in Gen.Choose(0, 800)
             from daysToExpiry in Gen.Choose(1, 3 * 365)
             from right in Gen.Elements(OptionRight.Call, OptionRight.Put)
             select new QuantLibCase(
                 spot,
                 spot * moneynessInPercent / 100.0,
                 volatilityInPercent / 100.0,
                 rateInBasisPoints / 10_000.0,
                 dividendInBasisPoints / 10_000.0,
                 daysToExpiry,
                 right)).ToArbitrary();
    }

    [Property(Arbitrary = [typeof(QuantLibCases)], MaxTest = 300)]
    public void Value_and_greeks_agree_with_quantlib_for_a_european_option(QuantLibCase option)
    {
        var expected = QuantLibValuationOf(option);

        var actual = BlackScholesModel.Value(
            new UnderlyingMarket(option.Spot, option.Volatility, option.RiskFreeRate, option.DividendYield),
            option.Right,
            option.Strike,
            option.DaysToExpiry / DaysPerYear);

        actual.TheoreticalValue.ShouldBe(expected.TheoreticalValue, ToleranceOf(expected.TheoreticalValue));
        actual.Delta.ShouldBe(expected.Delta, 1e-9);
        actual.Gamma.ShouldBe(expected.Gamma, ToleranceOf(expected.Gamma));
        actual.Vega.ShouldBe(expected.Vega, ToleranceOf(expected.Vega));
        actual.Theta.ShouldBe(expected.Theta, ToleranceOf(expected.Theta));
        actual.Rho.ShouldBe(expected.Rho, ToleranceOf(expected.Rho));
    }

    private static double ToleranceOf(double reference) => 1e-9 * Math.Max(1.0, Math.Abs(reference));

    private static OptionValuation QuantLibValuationOf(QuantLibCase option)
    {
        var today = new Date(15, Month.January, 2026);
        Settings.setEvaluationDate(today);
        DayCounter dayCounter = new Actual365Fixed();
        var spot = new Handle<Quote>(new SimpleQuote(option.Spot));
        var riskFreeCurve = new Handle<YieldTermStructure>(new FlatForward(today, option.RiskFreeRate, dayCounter));
        var dividendCurve = new Handle<YieldTermStructure>(new FlatForward(today, option.DividendYield, dayCounter));
        var volatilitySurface = new Handle<BlackVolTermStructure>(new BlackConstantVol(today, new NullCalendar(), option.Volatility, dayCounter));
        var process = new BlackScholesMertonProcess(spot, dividendCurve, riskFreeCurve, volatilitySurface);
        var payoff = new PlainVanillaPayoff(option.Right == OptionRight.Call ? QLNet.Option.Type.Call : QLNet.Option.Type.Put, option.Strike);
        var vanilla = new VanillaOption(payoff, new EuropeanExercise(today + option.DaysToExpiry));
        vanilla.setPricingEngine(new AnalyticEuropeanEngine(process));
        return new OptionValuation(
            vanilla.NPV(),
            vanilla.delta(),
            vanilla.gamma(),
            vanilla.vega(),
            vanilla.theta(),
            vanilla.rho());
    }
}
