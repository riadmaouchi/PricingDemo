using System.Buffers;
using System.Numerics;

namespace Pricing.Entities;

public readonly record struct SmileObservation(double Strike, double Volatility, double Weight);

public readonly record struct SmileResidual(double LogMoneyness, double Volatility, double Weight);

public sealed record VolatilitySmile(
    double Level,
    double WingSlope,
    double Skew,
    double Shift,
    double Curvature,
    double Forward,
    double YearsToExpiry,
    double RootMeanSquareError)
{
    public const double ResidualBandwidth = 0.04;
    private const double OwnQuoteTolerance = 1e-9;

    public IReadOnlyList<SmileResidual> Residuals { get; init; } = [];

    public double ResidualShrinkage { get; init; }

    public double CorrectionGridStart { get; init; }

    public double CorrectionGridStep { get; init; }

    public IReadOnlyList<double> CorrectionGrid { get; init; } = [];

    public IReadOnlyList<double> CorrectionsFromNeighbours { get; init; } = [];

    public VolatilitySmile WithCorrectionGrid(double gridStep)
    {
        if (Residuals.Count == 0)
        {
            return this;
        }

        var reach = 4 * ResidualBandwidth;
        var start = Residuals[0].LogMoneyness - reach;
        var pointCount = (int)Math.Ceiling((Residuals[^1].LogMoneyness + reach - start) / gridStep) + 1;
        using var columns = ResidualColumns.Of(Residuals);
        var grid = new double[pointCount];
        for (var index = 0; index < grid.Length; index++)
        {
            grid[index] = columns.KernelCorrectionAt(start + (index * gridStep), ResidualShrinkage, excludesOwnQuote: false);
        }

        var fromNeighbours = new double[Residuals.Count];
        for (var index = 0; index < fromNeighbours.Length; index++)
        {
            fromNeighbours[index] = columns.KernelCorrectionAt(columns.LogMoneyness[index], ResidualShrinkage, excludesOwnQuote: true);
        }

        return this with
        {
            CorrectionGridStart = start,
            CorrectionGridStep = gridStep,
            CorrectionGrid = grid,
            CorrectionsFromNeighbours = fromNeighbours,
        };
    }

    public double TotalVarianceAt(double logMoneyness)
    {
        var distance = logMoneyness - Shift;
        return Level + (WingSlope * ((Skew * distance) + Math.Sqrt((distance * distance) + (Curvature * Curvature))));
    }

    public double VolatilityAt(double strike)
    {
        if (!(strike > 0) || !(YearsToExpiry > 0))
        {
            return double.NaN;
        }

        var logMoneyness = Math.Log(strike / Forward);
        var totalVariance = TotalVarianceAt(logMoneyness);
        if (!(totalVariance > 0))
        {
            return double.NaN;
        }

        var volatility = Math.Sqrt(totalVariance / YearsToExpiry) + InterpolatedCorrectionAt(logMoneyness);
        return volatility > 0 ? volatility : double.NaN;
    }

    public double InterpolatedCorrectionAt(double logMoneyness)
    {
        if (CorrectionGrid.Count == 0)
        {
            return ResidualCorrectionAt(logMoneyness);
        }

        var position = (logMoneyness - CorrectionGridStart) / CorrectionGridStep;
        if (position <= 0 || position >= CorrectionGrid.Count - 1)
        {
            return 0;
        }

        var lower = (int)position;
        var fraction = position - lower;
        return CorrectionGrid[lower] + (fraction * (CorrectionGrid[lower + 1] - CorrectionGrid[lower]));
    }

    public double VolatilityFromNeighboursAt(double strike)
    {
        if (!(strike > 0) || !(YearsToExpiry > 0))
        {
            return double.NaN;
        }

        var logMoneyness = Math.Log(strike / Forward);
        var totalVariance = TotalVarianceAt(logMoneyness);
        if (!(totalVariance > 0))
        {
            return double.NaN;
        }

        var volatility = Math.Sqrt(totalVariance / YearsToExpiry) + CorrectionFromNeighboursAt(logMoneyness);
        return volatility > 0 ? volatility : double.NaN;
    }

    public double ResidualCorrectionAt(double logMoneyness) => ResidualCorrectionAt(logMoneyness, excludesOwnQuote: false);

    private double CorrectionFromNeighboursAt(double logMoneyness)
    {
        if (CorrectionsFromNeighbours.Count == 0)
        {
            return ResidualCorrectionAt(logMoneyness, excludesOwnQuote: true);
        }

        var own = FirstResidualFrom(logMoneyness - OwnQuoteTolerance);
        var hasOwnQuote = own < Residuals.Count && Math.Abs(Residuals[own].LogMoneyness - logMoneyness) < OwnQuoteTolerance;
        return hasOwnQuote ? CorrectionsFromNeighbours[own] : InterpolatedCorrectionAt(logMoneyness);
    }

    private double ResidualCorrectionAt(double logMoneyness, bool excludesOwnQuote)
    {
        if (Residuals.Count == 0)
        {
            return 0;
        }

        using var columns = ResidualColumns.Of(Residuals);
        return columns.KernelCorrectionAt(logMoneyness, ResidualShrinkage, excludesOwnQuote);
    }

    private readonly struct ResidualColumns(double[] logMoneyness, double[] volatilities, double[] weights, int count) : IDisposable
    {
        public ReadOnlySpan<double> LogMoneyness => logMoneyness.AsSpan(0, count);

        public static ResidualColumns Of(IReadOnlyList<SmileResidual> residuals)
        {
            var logMoneyness = ArrayPool<double>.Shared.Rent(residuals.Count);
            var volatilities = ArrayPool<double>.Shared.Rent(residuals.Count);
            var weights = ArrayPool<double>.Shared.Rent(residuals.Count);
            for (var index = 0; index < residuals.Count; index++)
            {
                (logMoneyness[index], volatilities[index], weights[index]) = residuals[index];
            }

            return new ResidualColumns(logMoneyness, volatilities, weights, residuals.Count);
        }

        public void Dispose()
        {
            ArrayPool<double>.Shared.Return(logMoneyness);
            ArrayPool<double>.Shared.Return(volatilities);
            ArrayPool<double>.Shared.Return(weights);
        }

        public double KernelCorrectionAt(double at, double shrinkage, bool excludesOwnQuote)
        {
            var reach = 4 * ResidualBandwidth;
            var first = FirstIndexFrom(at - reach, inclusive: true);
            var windowCount = FirstIndexFrom(at + reach, inclusive: false) - first;
            var neighbours = logMoneyness.AsSpan(first, windowCount);
            var windowVolatilities = volatilities.AsSpan(first, windowCount);
            var windowWeights = weights.AsSpan(first, windowCount);
            var lanes = Vector<double>.Count;
            var ats = new Vector<double>(at);
            var inverseBandwidth = new Vector<double>(1 / ResidualBandwidth);
            var minusHalf = new Vector<double>(-0.5);
            var ownQuoteTolerance = new Vector<double>(OwnQuoteTolerance);
            var weightedResiduals = Vector<double>.Zero;
            var kernels = Vector<double>.Zero;
            var index = 0;
            for (; index <= windowCount - lanes; index += lanes)
            {
                var neighbour = new Vector<double>(neighbours[index..]);
                var distance = (ats - neighbour) * inverseBandwidth;
                var kernel = new Vector<double>(windowWeights[index..]) * Vector.Exp(minusHalf * distance * distance);
                if (excludesOwnQuote)
                {
                    kernel = Vector.ConditionalSelect(Vector.LessThan(Vector.Abs(neighbour - ats), ownQuoteTolerance), Vector<double>.Zero, kernel);
                }

                weightedResiduals += kernel * new Vector<double>(windowVolatilities[index..]);
                kernels += kernel;
            }

            var weighted = Vector.Sum(weightedResiduals);
            var total = shrinkage + Vector.Sum(kernels);
            for (; index < windowCount; index++)
            {
                if (excludesOwnQuote && Math.Abs(neighbours[index] - at) < OwnQuoteTolerance)
                {
                    continue;
                }

                var distance = (at - neighbours[index]) / ResidualBandwidth;
                var kernel = windowWeights[index] * Math.Exp(-0.5 * distance * distance);
                weighted += kernel * windowVolatilities[index];
                total += kernel;
            }

            return total > 0 ? weighted / total : 0;
        }

        private int FirstIndexFrom(double bound, bool inclusive)
        {
            int low = 0, high = count;
            while (low < high)
            {
                var middle = (low + high) / 2;
                if (inclusive ? logMoneyness[middle] < bound : logMoneyness[middle] <= bound)
                {
                    low = middle + 1;
                }
                else
                {
                    high = middle;
                }
            }

            return low;
        }
    }

    private int FirstResidualFrom(double logMoneyness)
    {
        int low = 0, high = Residuals.Count;
        while (low < high)
        {
            var middle = (low + high) / 2;
            if (Residuals[middle].LogMoneyness < logMoneyness)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low;
    }

    public double AtTheMoneyVolatility => VolatilityAt(Forward);
}
