namespace PricingParameters.Api;

public sealed record HoldExpiryPricingParametersRequest(
    double? Volatility,
    double? RiskFreeRate,
    double? DividendYield,
    long ExpectedVersion,
    string? Reason = null);
