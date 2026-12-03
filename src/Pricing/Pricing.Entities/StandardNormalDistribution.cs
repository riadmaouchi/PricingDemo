namespace Pricing.Entities;

public static class StandardNormalDistribution
{
    private const double InverseSquareRootOfTwoPi = 0.398942280401432677939946059934;
    private const double SquareRootOfTwoPi = 2.506628274631000502415765284811;
    private const double RationalApproximationLimit = 7.07106781186547;
    private const double ProbabilityUnderflowLimit = 37.0;

    public static double Density(double x) => InverseSquareRootOfTwoPi * Math.Exp(-0.5 * x * x);

    public static double CumulativeProbability(double x)
    {
        var absoluteX = Math.Abs(x);
        if (absoluteX > ProbabilityUnderflowLimit)
        {
            return x > 0 ? 1.0 : 0.0;
        }

        var exponential = Math.Exp(-0.5 * absoluteX * absoluteX);
        var tailProbability = absoluteX < RationalApproximationLimit
            ? exponential * EvaluateTailNumerator(absoluteX) / EvaluateTailDenominator(absoluteX)
            : exponential / EvaluateContinuedFraction(absoluteX) / SquareRootOfTwoPi;
        return x > 0 ? 1.0 - tailProbability : tailProbability;
    }

    private static double EvaluateTailNumerator(double x)
    {
        var value = (0.0352624965998911 * x) + 0.700383064443688;
        value = (value * x) + 6.37396220353165;
        value = (value * x) + 33.912866078383;
        value = (value * x) + 112.079291497871;
        value = (value * x) + 221.213596169931;
        return (value * x) + 220.206867912376;
    }

    private static double EvaluateTailDenominator(double x)
    {
        var value = (0.0883883476483184 * x) + 1.75566716318264;
        value = (value * x) + 16.064177579207;
        value = (value * x) + 86.7807322029461;
        value = (value * x) + 296.564248779674;
        value = (value * x) + 637.333633378831;
        value = (value * x) + 793.826512519948;
        return (value * x) + 440.413735824752;
    }

    private static double EvaluateContinuedFraction(double x)
    {
        var value = x + 0.65;
        value = x + (4.0 / value);
        value = x + (3.0 / value);
        value = x + (2.0 / value);
        return x + (1.0 / value);
    }
}
