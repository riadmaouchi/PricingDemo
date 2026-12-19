namespace Pricing.Entities;

public sealed record ExpiryPricingHold(DateOnly ExpiryDate, double? Volatility, double? RiskFreeRate, double? DividendYield);

public sealed record UnderlyingPricingParameters(double Volatility, double RiskFreeRate, double DividendYield, long Version, bool ForcesVolatility = false, bool ForcesCarry = false)
{
    public IReadOnlyList<ExpiryPricingHold> ExpiryHolds { get; init; } = [];

    public UnderlyingPricingParameters ForExpiry(DateOnly expiryDate)
    {
        if (ExpiryHolds.FirstOrDefault(candidate => candidate.ExpiryDate == expiryDate) is not { } hold)
        {
            return ExpiryHolds.Count == 0 ? this : this with { ExpiryHolds = [] };
        }

        var forcesCarry = hold.RiskFreeRate is not null && hold.DividendYield is not null;
        return this with
        {
            Volatility = hold.Volatility ?? Volatility,
            ForcesVolatility = ForcesVolatility || hold.Volatility is not null,
            RiskFreeRate = forcesCarry ? hold.RiskFreeRate!.Value : RiskFreeRate,
            DividendYield = forcesCarry ? hold.DividendYield!.Value : DividendYield,
            ForcesCarry = ForcesCarry || forcesCarry,
            ExpiryHolds = [],
        };
    }
}
