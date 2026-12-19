namespace PricingParameters.Entities;

public sealed record ExpiryPricingHold(DateOnly ExpiryDate, double? Volatility, double? RiskFreeRate, double? DividendYield)
{
    public bool ForcesVolatility => Volatility is not null;

    public bool ForcesCarry => RiskFreeRate is not null && DividendYield is not null;

    public bool HoldsNothing => !ForcesVolatility && !ForcesCarry;

    public (double Volatility, double RiskFreeRate, double DividendYield) Over(double volatility, double riskFreeRate, double dividendYield) =>
        (Volatility ?? volatility, ForcesCarry ? RiskFreeRate!.Value : riskFreeRate, ForcesCarry ? DividendYield!.Value : dividendYield);
}
