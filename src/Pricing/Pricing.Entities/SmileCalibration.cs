using System.Numerics;

namespace Pricing.Entities;

public static class SmileCalibration
{
    public const int MinimumObservations = 5;
    private const double SmallestCurvature = 0.005;
    private const double LargestCurvature = 2.0;
    private const int MaximumIterations = 400;
    private const double Convergence = 1e-14;

    public static VolatilitySmile? Fit(
        ReadOnlySpan<SmileObservation> observations,
        double forward,
        double yearsToExpiry,
        VolatilitySmile? startingSmile = null)
    {
        if (!(forward > 0) || !(yearsToExpiry > 0))
        {
            return null;
        }

        var usable = UsableObservations(observations);
        if (usable.Length < MinimumObservations)
        {
            return null;
        }

        var points = new CalibrationPoints(
            Array.ConvertAll(usable, observation => Math.Log(observation.Strike / forward)),
            Array.ConvertAll(usable, observation => observation.Volatility * observation.Volatility * yearsToExpiry),
            Array.ConvertAll(usable, observation => TotalVarianceWeight(observation, yearsToExpiry)));
        var lowestMoneyness = points.LogMoneyness.Min();
        var highestMoneyness = points.LogMoneyness.Max();
        var start = startingSmile is { Curvature: > 0 } previous
            ? (Shift: Math.Clamp(previous.Shift, lowestMoneyness, highestMoneyness), previous.Curvature)
            : (Shift: 0.0, Curvature: 0.1);

        var firstFit = FitSviCurve(points, start, lowestMoneyness, highestMoneyness, forward, yearsToExpiry);
        var trusted = DownweightOutliers(usable, firstFit);
        for (var index = 0; index < trusted.Length; index++)
        {
            points.Weights[index] = TotalVarianceWeight(trusted[index], yearsToExpiry);
        }

        var smile = FitSviCurve(points, (firstFit.Shift, firstFit.Curvature), lowestMoneyness, highestMoneyness, forward, yearsToExpiry);
        var corrected = (smile with
        {
            Residuals = ResidualsOf(trusted, smile),
            ResidualShrinkage = MedianWeight(usable) * 0.5,
        }).WithCorrectionGrid(VolatilitySmile.ResidualBandwidth / 4);
        return corrected with { RootMeanSquareError = VolatilityError(usable, corrected) };
    }

    public static double OutlierWeightFactor(double residual, double residualScale)
    {
        var standardised = residual / (OutlierScaleMultiple * residualScale);
        return 1 / (1 + (standardised * standardised));
    }

    private const double OutlierScaleMultiple = 3;
    private const double SmallestResidualScale = 0.002;

    private static VolatilitySmile FitSviCurve(
        CalibrationPoints points,
        (double Shift, double Curvature) start,
        double lowestMoneyness,
        double highestMoneyness,
        double forward,
        double yearsToExpiry)
    {
        var best = MinimiseOverShiftAndCurvature(points, start, lowestMoneyness, highestMoneyness);
        var wings = SolveWingsFor(points, best.Shift, best.Curvature);
        return new VolatilitySmile(wings.Level, wings.Slope, wings.Skew, best.Shift, best.Curvature, forward, yearsToExpiry, 0);
    }

    private static SmileObservation[] DownweightOutliers(SmileObservation[] observations, VolatilitySmile smile)
    {
        var residuals = Array.ConvertAll(observations, observation => observation.Volatility - smile.VolatilityAt(observation.Strike));
        var absoluteResiduals = Array.ConvertAll(residuals, residual => double.IsFinite(residual) ? Math.Abs(residual) : 0);
        Array.Sort(absoluteResiduals);
        var residualScale = Math.Max(1.4826 * absoluteResiduals[absoluteResiduals.Length / 2], SmallestResidualScale);
        var trusted = new SmileObservation[observations.Length];
        for (var index = 0; index < observations.Length; index++)
        {
            var factor = double.IsFinite(residuals[index]) ? OutlierWeightFactor(residuals[index], residualScale) : 1;
            trusted[index] = observations[index] with { Weight = observations[index].Weight * factor };
        }

        return trusted;
    }

    public static double TotalVarianceWeight(SmileObservation observation, double yearsToExpiry)
    {
        var totalVarianceSensitivity = 2 * observation.Volatility * yearsToExpiry;
        return observation.Weight / (totalVarianceSensitivity * totalVarianceSensitivity);
    }

    private static SmileObservation[] UsableObservations(ReadOnlySpan<SmileObservation> observations)
    {
        var usable = new List<SmileObservation>(observations.Length);
        foreach (var observation in observations)
        {
            if (observation.Strike > 0 && observation.Volatility > 0 && double.IsFinite(observation.Volatility) && observation.Weight > 0)
            {
                usable.Add(observation);
            }
        }

        return [.. usable];
    }

    private static SmileResidual[] ResidualsOf(SmileObservation[] observations, VolatilitySmile smile)
    {
        var residuals = new List<SmileResidual>(observations.Length);
        foreach (var observation in observations)
        {
            var fitted = smile.VolatilityAt(observation.Strike);
            if (fitted > 0)
            {
                residuals.Add(new SmileResidual(Math.Log(observation.Strike / smile.Forward), observation.Volatility - fitted, observation.Weight));
            }
        }

        residuals.Sort((left, right) => left.LogMoneyness.CompareTo(right.LogMoneyness));
        return [.. residuals];
    }

    private static double MedianWeight(SmileObservation[] observations)
    {
        var weights = Array.ConvertAll(observations, observation => observation.Weight);
        Array.Sort(weights);
        return weights[weights.Length / 2];
    }

    private sealed record CalibrationPoints(double[] LogMoneyness, double[] TotalVariances, double[] Weights);

    private readonly record struct Wings(double Level, double Slope, double Skew, double WeightedSquaredError);

    private static (double Shift, double Curvature) MinimiseOverShiftAndCurvature(
        CalibrationPoints points,
        (double Shift, double Curvature) start,
        double lowestMoneyness,
        double highestMoneyness)
    {
        double Error(double shift, double logCurvature)
        {
            var clampedShift = Math.Clamp(shift, lowestMoneyness, highestMoneyness);
            var curvature = Math.Clamp(Math.Exp(logCurvature), SmallestCurvature, LargestCurvature);
            return SolveWingsFor(points, clampedShift, curvature).WeightedSquaredError;
        }

        var simplex = new (double Shift, double LogCurvature, double Error)[3];
        var startLog = Math.Log(start.Curvature);
        var moneynessRange = Math.Max(highestMoneyness - lowestMoneyness, 0.05);
        simplex[0] = (start.Shift, startLog, Error(start.Shift, startLog));
        simplex[1] = (start.Shift + (0.1 * moneynessRange), startLog, Error(start.Shift + (0.1 * moneynessRange), startLog));
        simplex[2] = (start.Shift, startLog + 0.5, Error(start.Shift, startLog + 0.5));

        for (var iteration = 0; iteration < MaximumIterations; iteration++)
        {
            Array.Sort(simplex, (left, right) => left.Error.CompareTo(right.Error));
            if (Math.Abs(simplex[2].Error - simplex[0].Error) <= Convergence * Math.Max(1, simplex[0].Error))
            {
                break;
            }

            var centroidShift = (simplex[0].Shift + simplex[1].Shift) / 2;
            var centroidLog = (simplex[0].LogCurvature + simplex[1].LogCurvature) / 2;
            var worst = simplex[2];
            var reflected = Point(centroidShift, centroidLog, worst, -1);
            if (reflected.Error < simplex[0].Error)
            {
                var expanded = Point(centroidShift, centroidLog, worst, -2);
                simplex[2] = expanded.Error < reflected.Error ? expanded : reflected;
            }
            else if (reflected.Error < simplex[1].Error)
            {
                simplex[2] = reflected;
            }
            else
            {
                var contracted = Point(centroidShift, centroidLog, worst, 0.5);
                if (contracted.Error < worst.Error)
                {
                    simplex[2] = contracted;
                }
                else
                {
                    for (var vertex = 1; vertex < simplex.Length; vertex++)
                    {
                        var shift = (simplex[0].Shift + simplex[vertex].Shift) / 2;
                        var logCurvature = (simplex[0].LogCurvature + simplex[vertex].LogCurvature) / 2;
                        simplex[vertex] = (shift, logCurvature, Error(shift, logCurvature));
                    }
                }
            }
        }

        Array.Sort(simplex, (left, right) => left.Error.CompareTo(right.Error));
        return (
            Math.Clamp(simplex[0].Shift, lowestMoneyness, highestMoneyness),
            Math.Clamp(Math.Exp(simplex[0].LogCurvature), SmallestCurvature, LargestCurvature));

        (double Shift, double LogCurvature, double Error) Point(double shift, double logCurvature, (double Shift, double LogCurvature, double Error) worst, double factor)
        {
            var movedShift = shift + (factor * (worst.Shift - shift));
            var movedLog = logCurvature + (factor * (worst.LogCurvature - logCurvature));
            return (movedShift, movedLog, Error(movedShift, movedLog));
        }
    }

    private static Wings SolveWingsFor(CalibrationPoints points, double shift, double curvature)
    {
        var (s1, sy, sz, syy, syz, szz, sw, syw, szw) = WeightedMomentsOf(points, shift, curvature);
        var (tilt, wing) = SolveTiltAndWing(s1, sy, sz, syy, syz, szz, sw, syw, szw);
        wing = Math.Max(wing, 0);
        tilt = Math.Clamp(tilt, -0.999 * wing, 0.999 * wing);
        var level = (sw - (tilt * sy) - (wing * sz)) / s1;
        level = Math.Max(level, -Math.Sqrt(Math.Max((wing * wing) - (tilt * tilt), 0)));

        var squaredError = WeightedSquaredErrorOf(points, shift, curvature, level, tilt, wing);
        var slope = wing / curvature;
        var skew = wing > 0 ? tilt / wing : 0;
        return new Wings(level, slope, skew, squaredError);
    }

    private static (double S1, double Sy, double Sz, double Syy, double Syz, double Szz, double Sw, double Syw, double Szw) WeightedMomentsOf(
        CalibrationPoints points,
        double shift,
        double curvature)
    {
        var logMoneyness = points.LogMoneyness.AsSpan();
        var totalVariances = points.TotalVariances.AsSpan();
        var weights = points.Weights.AsSpan();
        var lanes = Vector<double>.Count;
        var shifts = new Vector<double>(shift);
        var curvatures = new Vector<double>(curvature);
        Vector<double> s1 = default, sy = default, sz = default, syy = default, syz = default, szz = default, sw = default, syw = default, szw = default;
        var index = 0;
        for (; index <= logMoneyness.Length - lanes; index += lanes)
        {
            var y = (new Vector<double>(logMoneyness[index..]) - shifts) / curvatures;
            var z = Vector.SquareRoot((y * y) + Vector<double>.One);
            var weight = new Vector<double>(weights[index..]);
            var weightedVariance = weight * new Vector<double>(totalVariances[index..]);
            var weightedY = weight * y;
            var weightedZ = weight * z;
            s1 += weight;
            sy += weightedY;
            sz += weightedZ;
            syy += weightedY * y;
            syz += weightedY * z;
            szz += weightedZ * z;
            sw += weightedVariance;
            syw += weightedVariance * y;
            szw += weightedVariance * z;
        }

        var moments = (S1: Vector.Sum(s1), Sy: Vector.Sum(sy), Sz: Vector.Sum(sz), Syy: Vector.Sum(syy), Syz: Vector.Sum(syz), Szz: Vector.Sum(szz), Sw: Vector.Sum(sw), Syw: Vector.Sum(syw), Szw: Vector.Sum(szw));
        for (; index < logMoneyness.Length; index++)
        {
            var y = (logMoneyness[index] - shift) / curvature;
            var z = Math.Sqrt((y * y) + 1);
            var weight = weights[index];
            var weightedVariance = weight * totalVariances[index];
            moments = (
                moments.S1 + weight,
                moments.Sy + (weight * y),
                moments.Sz + (weight * z),
                moments.Syy + (weight * y * y),
                moments.Syz + (weight * y * z),
                moments.Szz + (weight * z * z),
                moments.Sw + weightedVariance,
                moments.Syw + (weightedVariance * y),
                moments.Szw + (weightedVariance * z));
        }

        return moments;
    }

    private static double WeightedSquaredErrorOf(CalibrationPoints points, double shift, double curvature, double level, double tilt, double wing)
    {
        var logMoneyness = points.LogMoneyness.AsSpan();
        var totalVariances = points.TotalVariances.AsSpan();
        var weights = points.Weights.AsSpan();
        var lanes = Vector<double>.Count;
        var shifts = new Vector<double>(shift);
        var curvatures = new Vector<double>(curvature);
        var levels = new Vector<double>(level);
        var tilts = new Vector<double>(tilt);
        var wings = new Vector<double>(wing);
        var squaredErrors = Vector<double>.Zero;
        var index = 0;
        for (; index <= logMoneyness.Length - lanes; index += lanes)
        {
            var y = (new Vector<double>(logMoneyness[index..]) - shifts) / curvatures;
            var residual = levels + (tilts * y) + (wings * Vector.SquareRoot((y * y) + Vector<double>.One)) - new Vector<double>(totalVariances[index..]);
            squaredErrors += new Vector<double>(weights[index..]) * residual * residual;
        }

        var squaredError = Vector.Sum(squaredErrors);
        for (; index < logMoneyness.Length; index++)
        {
            var y = (logMoneyness[index] - shift) / curvature;
            var residual = level + (tilt * y) + (wing * Math.Sqrt((y * y) + 1)) - totalVariances[index];
            squaredError += weights[index] * residual * residual;
        }

        return squaredError;
    }

    private static (double Tilt, double Wing) SolveTiltAndWing(
        double a11, double a12, double a13, double a22, double a23, double a33, double b1, double b2, double b3)
    {
        var determinant = (a11 * ((a22 * a33) - (a23 * a23))) - (a12 * ((a12 * a33) - (a23 * a13))) + (a13 * ((a12 * a23) - (a22 * a13)));
        if (Math.Abs(determinant) < 1e-300)
        {
            return (0, 0);
        }

        var tilt = ((a11 * ((b2 * a33) - (a23 * b3))) - (b1 * ((a12 * a33) - (a23 * a13))) + (a13 * ((a12 * b3) - (b2 * a13)))) / determinant;
        var wing = ((a11 * ((a22 * b3) - (b2 * a23))) - (a12 * ((a12 * b3) - (b2 * a13))) + (b1 * ((a12 * a23) - (a22 * a13)))) / determinant;
        return (tilt, wing);
    }

    private static double VolatilityError(SmileObservation[] observations, VolatilitySmile smile)
    {
        var sum = 0.0;
        foreach (var observation in observations)
        {
            var error = smile.VolatilityAt(observation.Strike) - observation.Volatility;
            sum += error * error;
        }

        return Math.Sqrt(sum / observations.Length);
    }
}
