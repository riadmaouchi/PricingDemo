using FsCheck.Xunit;

namespace Pricing.Entities.Tests;

public sealed class StandardNormalDistributionTests
{
    [Theory]
    [InlineData(0.0, 0.5)]
    [InlineData(1.0, 0.841344746068543)]
    [InlineData(1.96, 0.975002104851780)]
    [InlineData(-2.5, 0.006209665325776)]
    [InlineData(8.0, 0.999999999999999)]
    [InlineData(-40.0, 0.0)]
    [InlineData(40.0, 1.0)]
    public void Cumulative_probability_matches_reference_values(double x, double expectedProbability) =>
        StandardNormalDistribution.CumulativeProbability(x).ShouldBe(expectedProbability, 1e-12);

    [Theory]
    [InlineData(-7.5, 3.1908916729109203e-14)]
    [InlineData(-8.0, 6.22096057427182e-16)]
    [InlineData(-10.0, 7.619853024160593e-24)]
    [InlineData(-20.0, 2.7536241186063314e-89)]
    [InlineData(-30.0, 4.9067139271487634e-198)]
    public void Far_left_tail_probability_keeps_its_relative_precision(double x, double expectedProbability) =>
        (StandardNormalDistribution.CumulativeProbability(x) / expectedProbability).ShouldBe(1.0, 1e-8);

    [Fact]
    public void Density_at_zero_is_the_inverse_square_root_of_two_pi() =>
        StandardNormalDistribution.Density(0).ShouldBe(1.0 / Math.Sqrt(2 * Math.PI), 1e-15);

    [Property]
    public bool Cumulative_probabilities_of_opposite_points_sum_to_one(double x) =>
        !double.IsFinite(x) || Math.Abs(StandardNormalDistribution.CumulativeProbability(x) + StandardNormalDistribution.CumulativeProbability(-x) - 1.0) < 1e-14;

    [Property]
    public bool Cumulative_probability_never_decreases(double first, double second)
    {
        if (!double.IsFinite(first) || !double.IsFinite(second))
        {
            return true;
        }

        var (lower, upper) = first <= second ? (first, second) : (second, first);
        return StandardNormalDistribution.CumulativeProbability(lower) <= StandardNormalDistribution.CumulativeProbability(upper);
    }
}
