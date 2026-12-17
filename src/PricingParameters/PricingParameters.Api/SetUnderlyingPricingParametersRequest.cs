namespace PricingParameters.Api;

public sealed record SetUnderlyingPricingParametersRequest(
    double Volatility,
    double RiskFreeRate,
    double DividendYield,
    long? ExpectedVersion,
    bool ForcesVolatility = false,
    bool ForcesCarry = false,
    string? Reason = null);
