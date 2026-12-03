namespace Pricing.Entities.Tests;

public sealed class CandidateSurfaceTests
{
    [Fact]
    public void Black_prices_and_their_inverse_agree()
    {
        foreach (var (moneyness, variance) in new[] { (-0.5, 0.01), (0.0, 0.04), (0.3, 0.2), (1.0, 0.5) })
        {
            NormalisedBlack.TotalVarianceOf(moneyness, NormalisedBlack.OutOfTheMoneyPrice(moneyness, variance)).ShouldBe(variance, 1e-9);
            (NormalisedBlack.CallPrice(moneyness, variance) - NormalisedBlack.PutPrice(moneyness, variance)).ShouldBe(1 - Math.Exp(moneyness), 1e-12);
        }

        NormalisedBlack.CallPrice(-0.1, 0).ShouldBe(1 - Math.Exp(-0.1), 1e-12);
    }

    [Fact]
    public void A_variance_falling_with_maturity_where_options_are_quoted_is_found_and_a_rising_one_is_not()
    {
        var rising = new VolatilitySurface([new SurfaceSlice(0.25, 0.02, -0.3, 0.1), new SurfaceSlice(0.5, 0.05, -0.3, 0.2)], 0);
        var falling = new VolatilitySurface([new SurfaceSlice(0.25, 0.04, 0, 0.1), new SurfaceSlice(0.5, 0.02, 0, 0.1)], 0);

        StaticArbitrageCheck.WhereQuoted(rising, [(0.25, 0.02), (0.5, 0.05)]).ShouldBeEmpty();
        StaticArbitrageCheck.WhereQuoted(falling, [(0.25, 0.04), (0.5, 0.02)]).ShouldContain(breach => breach.Kind == StaticArbitrageCheck.CalendarArbitrage);
    }
}
