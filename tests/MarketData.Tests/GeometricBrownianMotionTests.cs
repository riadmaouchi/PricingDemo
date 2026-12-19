using MarketData.Entities;

namespace MarketData.Tests;

public sealed class GeometricBrownianMotionTests
{
    [Fact]
    public void Without_shock_nor_volatility_the_price_grows_at_the_drift()
    {
        var nextPrice = GeometricBrownianMotion.NextPrice(100, annualDrift: 0.05, annualVolatility: 0, TimeSpan.FromDays(365), standardNormalShock: 0);

        nextPrice.ShouldBe(100 * Math.Exp(0.05), 1e-9);
    }

    [Fact]
    public void Positive_shock_raises_and_negative_shock_lowers_the_price_symmetrically_in_log_space()
    {
        var up = GeometricBrownianMotion.NextPrice(100, 0, 0.5, TimeSpan.FromDays(1), 1);
        var down = GeometricBrownianMotion.NextPrice(100, 0, 0.5, TimeSpan.FromDays(1), -1);

        up.ShouldBeGreaterThan(100);
        down.ShouldBeLessThan(100);
        (Math.Log(up / 100) + Math.Log(down / 100)).ShouldBe(2 * -0.5 * 0.25 / 365, 1e-12);
    }

    [Fact]
    public void Shock_generator_is_deterministic_for_a_seed_and_roughly_standard_normal()
    {
        var first = new StandardNormalShockGenerator(new SeededUniformSequence(7));
        var second = new StandardNormalShockGenerator(new SeededUniformSequence(7));
        var shocks = Enumerable.Range(0, 20_000).Select(_ => first.NextShock()).ToArray();

        Enumerable.Range(0, 20_000).Select(_ => second.NextShock()).ShouldBe(shocks);
        shocks.Average().ShouldBe(0, 0.03);
        Math.Sqrt(shocks.Select(shock => shock * shock).Average()).ShouldBe(1, 0.03);
    }
}
