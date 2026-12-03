namespace Pricing.Entities;

public readonly record struct UnderlyingMarket(double Spot, double Volatility, double RiskFreeRate, double DividendYield);
