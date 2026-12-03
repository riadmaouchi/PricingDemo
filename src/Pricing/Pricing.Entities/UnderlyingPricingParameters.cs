namespace Pricing.Entities;

public sealed record UnderlyingPricingParameters(double Volatility, double RiskFreeRate, double DividendYield, long Version, bool ForcesVolatility = false, bool ForcesCarry = false);
