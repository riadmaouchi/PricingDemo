using PricingParameters.Contracts;
using PricingParameters.Entities;

namespace PricingParameters.Adapters;

public static class UnderlyingPricingParametersDescriptionMapping
{
    public static UnderlyingPricingParametersDescription ToDescription(this UnderlyingPricingParameters parameters) =>
        new(
            parameters.UnderlyingSymbol,
            parameters.Volatility,
            parameters.RiskFreeRate,
            parameters.DividendYield,
            parameters.Version,
            parameters.UpdatedAt,
            parameters.ForcesVolatility,
            parameters.ForcesCarry,
            parameters.Origin.ToString(),
            parameters.ChangedBy,
            [.. parameters.ExpiryHolds.Select(hold => new ExpiryPricingHoldDescription(hold.ExpiryDate, hold.Volatility, hold.RiskFreeRate, hold.DividendYield))]);

    public static PricingParametersRevisionDescription ToDescription(this PricingParametersRevision revision) =>
        new(
            revision.Version,
            revision.Volatility,
            revision.RiskFreeRate,
            revision.DividendYield,
            revision.ForcesVolatility,
            revision.ForcesCarry,
            revision.Origin.ToString(),
            revision.ChangedBy,
            revision.ChangedAt,
            revision.Reason);
}
