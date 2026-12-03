
namespace Pricing.Entities.Tests;

public sealed record PricingScenario(double Spot, double Strike, double Volatility, double RiskFreeRate, double DividendYield, double YearsToExpiry)
{
    public UnderlyingMarket Market => new(Spot, Volatility, RiskFreeRate, DividendYield);

    public UnderlyingMarket MarketWithSpot(double spot) => Market with { Spot = spot };

    public UnderlyingMarket MarketWithVolatility(double volatility) => Market with { Volatility = volatility };

    public double DiscountedSpot => Spot * Math.Exp(-DividendYield * YearsToExpiry);

    public double DiscountedStrike => Strike * Math.Exp(-RiskFreeRate * YearsToExpiry);
}
