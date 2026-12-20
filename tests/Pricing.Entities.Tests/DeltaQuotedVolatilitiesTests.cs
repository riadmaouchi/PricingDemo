namespace Pricing.Entities.Tests;

public sealed class DeltaQuotedVolatilitiesTests
{
    private sealed class SmileForTests(Func<double, double> volatilityAt) : ITotalVarianceSurface
    {
        public double TotalVarianceAt(double logMoneyness, double yearsToExpiry) => Math.Pow(volatilityAt(logMoneyness), 2) * yearsToExpiry;
    }

    [Fact]
    public void A_flat_surface_has_no_risk_reversal_nor_butterfly()
    {
        var quoted = DeltaQuotedVolatilities.Of(new SmileForTests(_ => 0.5), 0.25).ShouldNotBeNull();

        quoted.AtTheMoney.ShouldBe(0.5, 1e-9);
        quoted.Call25Delta.ShouldBe(0.5, 1e-9);
        quoted.Put25Delta.ShouldBe(0.5, 1e-9);
        quoted.RiskReversal.ShouldBe(0, 1e-9);
        quoted.Butterfly.ShouldBe(0, 1e-9);
    }

    [Fact]
    public void The_25_delta_vols_are_read_where_the_forward_delta_is_a_quarter_on_each_side()
    {
        const double years = 0.25;
        var standardDeviation = 0.5 * Math.Sqrt(years);
        var callStrike = (0.6744897501960817 * standardDeviation) + (standardDeviation * standardDeviation / 2);
        var putStrike = (-0.6744897501960817 * standardDeviation) + (standardDeviation * standardDeviation / 2);
        var marked = new SmileForTests(logMoneyness => Math.Abs(logMoneyness - callStrike) < 1e-6 ? 0.5 : Math.Abs(logMoneyness - putStrike) < 1e-6 ? 0.5 : 0.5 + (1e-3 * logMoneyness));

        var quoted = DeltaQuotedVolatilities.Of(marked, years).ShouldNotBeNull();

        quoted.Call25Delta.ShouldBe(0.5 + (1e-3 * callStrike), 1e-6);
        quoted.Put25Delta.ShouldBe(0.5 + (1e-3 * putStrike), 1e-6);
    }

    [Fact]
    public void A_skewed_smile_shows_a_negative_risk_reversal_and_a_convex_one_a_positive_butterfly()
    {
        var skewed = DeltaQuotedVolatilities.Of(new SmileForTests(logMoneyness => 0.5 - (0.2 * logMoneyness)), 0.25).ShouldNotBeNull();
        var convex = DeltaQuotedVolatilities.Of(new SmileForTests(logMoneyness => 0.5 + (0.4 * logMoneyness * logMoneyness)), 0.25).ShouldNotBeNull();

        skewed.RiskReversal.ShouldBeLessThan(0);
        Math.Abs(skewed.Butterfly).ShouldBeLessThan(Math.Abs(skewed.RiskReversal) / 10);
        Math.Abs(convex.RiskReversal).ShouldBeLessThan(convex.Butterfly);
        convex.Butterfly.ShouldBeGreaterThan(0);
        skewed.Call25Delta.ShouldBeLessThan(skewed.AtTheMoney);
        skewed.Put25Delta.ShouldBeGreaterThan(skewed.AtTheMoney);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    public void An_expiry_already_past_has_no_quote(double years) =>
        DeltaQuotedVolatilities.Of(new SmileForTests(_ => 0.5), years).ShouldBeNull();

    [Fact]
    public void A_surface_without_variance_has_no_quote() =>
        DeltaQuotedVolatilities.Of(new SmileForTests(_ => 0), 0.25).ShouldBeNull();

    [Fact]
    public void A_smile_whose_upper_wing_never_falls_to_a_quarter_delta_has_no_quote()
    {
        DeltaQuotedVolatilities.Of(new SmileForTests(logMoneyness => logMoneyness == 0 ? 0.5 : 50), 0.25).ShouldBeNull();
        DeltaQuotedVolatilities.Of(new SmileForTests(logMoneyness => logMoneyness <= 0 ? 0.5 : 50), 0.25).ShouldBeNull();
    }
}
