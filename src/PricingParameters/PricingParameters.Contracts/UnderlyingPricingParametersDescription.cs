namespace PricingParameters.Contracts;

public sealed record UnderlyingPricingParametersDescription(
    string UnderlyingSymbol,
    double Volatility,
    double RiskFreeRate,
    double DividendYield,
    long Version,
    DateTimeOffset UpdatedAt,
    bool ForcesVolatility = false,
    bool ForcesCarry = false,
    string Origin = "Trader",
    string ChangedBy = "unattributed");

public sealed record PricingParametersRevisionDescription(
    long Version,
    double Volatility,
    double RiskFreeRate,
    double DividendYield,
    bool ForcesVolatility,
    bool ForcesCarry,
    string Origin,
    string ChangedBy,
    DateTimeOffset ChangedAt,
    string? Reason = null);
