using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;

namespace Pricing.Entities.Tests;

public sealed record ResidualCorrectionCase(SmileResidual[] Residuals, double Shrinkage, double GridStep);

public static class ResidualCorrectionArbitrary
{
    public static Arbitrary<ResidualCorrectionCase> Cases()
    {
        var residual =
            from logMoneynessInBasisPoints in Gen.Choose(-3_000, 3_000)
            from volatilityInBasisPoints in Gen.Choose(-500, 500)
            from weightInPercent in Gen.Choose(1, 100)
            select new SmileResidual(logMoneynessInBasisPoints / 10_000.0, volatilityInBasisPoints / 10_000.0, weightInPercent / 100.0);
        var shrinkage = Gen.Frequency((1, Gen.Constant(0.0)), (3, Gen.Choose(1, 200).Select(hundredths => hundredths / 100.0)));
        return (from count in Gen.Choose(1, 37)
                from residuals in residual.ArrayOf(count)
                from chosenShrinkage in shrinkage
                from gridStepInBasisPoints in Gen.Choose(20, 150)
                select new ResidualCorrectionCase([.. residuals.OrderBy(entry => entry.LogMoneyness)], chosenShrinkage, gridStepInBasisPoints / 10_000.0))
            .ToArbitrary();
    }
}

public sealed class ResidualCorrectionProperties
{
    private static readonly VolatilitySmile FlatSmile = new(0.04, 0, 0, 0, 0.1, 60_000, 0.25, 0);

    private static double ReferenceCorrection(IReadOnlyList<SmileResidual> residuals, double shrinkage, double at, bool excludesOwnQuote)
    {
        var weighted = 0.0;
        var total = shrinkage;
        var reach = 4 * VolatilitySmile.ResidualBandwidth;
        foreach (var residual in residuals)
        {
            var gap = at - residual.LogMoneyness;
            var isWithinReach = residual.LogMoneyness >= at - reach && residual.LogMoneyness <= at + reach;
            if (!isWithinReach || (excludesOwnQuote && Math.Abs(gap) < 1e-9))
            {
                continue;
            }

            var kernel = residual.Weight * Math.Exp(-0.5 * Math.Pow(gap / VolatilitySmile.ResidualBandwidth, 2));
            weighted += kernel * residual.Volatility;
            total += kernel;
        }

        return total > 0 ? weighted / total : 0;
    }

    [Property(Arbitrary = [typeof(ResidualCorrectionArbitrary)], MaxTest = 300)]
    public void The_correction_grid_is_the_shrunk_kernel_average_of_the_residuals_within_four_bandwidths(ResidualCorrectionCase scenario)
    {
        var smile = (FlatSmile with { Residuals = scenario.Residuals, ResidualShrinkage = scenario.Shrinkage }).WithCorrectionGrid(scenario.GridStep);

        for (var index = 0; index < smile.CorrectionGrid.Count; index++)
        {
            var at = smile.CorrectionGridStart + (index * smile.CorrectionGridStep);
            smile.CorrectionGrid[index].ShouldBe(ReferenceCorrection(scenario.Residuals, scenario.Shrinkage, at, excludesOwnQuote: false), 1e-12);
        }
    }

    [Property(Arbitrary = [typeof(ResidualCorrectionArbitrary)], MaxTest = 300)]
    public void The_correction_of_a_quoted_strike_comes_from_its_neighbours_only(ResidualCorrectionCase scenario)
    {
        var smile = (FlatSmile with { Residuals = scenario.Residuals, ResidualShrinkage = scenario.Shrinkage }).WithCorrectionGrid(scenario.GridStep);

        for (var index = 0; index < scenario.Residuals.Length; index++)
        {
            var own = scenario.Residuals[index].LogMoneyness;
            smile.CorrectionsFromNeighbours[index].ShouldBe(ReferenceCorrection(scenario.Residuals, scenario.Shrinkage, own, excludesOwnQuote: true), 1e-12);
        }
    }

    [Fact]
    public void A_lone_quote_without_shrinkage_gets_no_correction_from_neighbours_it_does_not_have()
    {
        var smile = (FlatSmile with { Residuals = [new SmileResidual(0.01, 0.02, 1)], ResidualShrinkage = 0 }).WithCorrectionGrid(0.01);

        smile.CorrectionsFromNeighbours.ShouldBe([0.0]);
    }
}
