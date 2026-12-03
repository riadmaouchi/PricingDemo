namespace MarketData.Entities;

public static class GeometricBrownianMotion
{
    private const double DaysPerYear = 365.0;

    public static double NextPrice(double currentPrice, double annualDrift, double annualVolatility, TimeSpan elapsed, double standardNormalShock)
    {
        var yearsElapsed = elapsed.TotalDays / DaysPerYear;
        var driftComponent = (annualDrift - (0.5 * annualVolatility * annualVolatility)) * yearsElapsed;
        var diffusionComponent = annualVolatility * Math.Sqrt(yearsElapsed) * standardNormalShock;
        return currentPrice * Math.Exp(driftComponent + diffusionComponent);
    }
}
