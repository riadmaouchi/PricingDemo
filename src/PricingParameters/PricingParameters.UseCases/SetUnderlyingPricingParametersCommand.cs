using PricingParameters.Entities;

namespace PricingParameters.UseCases;

public sealed record SetUnderlyingPricingParametersCommand(
    string UnderlyingSymbol,
    double Volatility,
    double RiskFreeRate,
    double DividendYield,
    long? ExpectedVersion,
    PricingParametersHold Hold = default,
    PricingParametersAuthor? Author = null,
    string? Reason = null);
