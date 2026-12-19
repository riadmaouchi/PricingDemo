namespace Pricing.Contracts;

[GenerateSerializer]
[Immutable]
[Alias("Pricing.UnderlyingPricingParametersUpdate")]
public sealed record UnderlyingPricingParametersUpdate(
    [property: Id(0)] double Volatility,
    [property: Id(1)] double RiskFreeRate,
    [property: Id(2)] double DividendYield,
    [property: Id(3)] long Version,
    [property: Id(4)] bool ForcesVolatility = false,
    [property: Id(5)] bool ForcesCarry = false,
    [property: Id(6)] IReadOnlyList<ExpiryPricingHoldUpdate>? ExpiryHolds = null);

[GenerateSerializer]
[Immutable]
[Alias("Pricing.ExpiryPricingHoldUpdate")]
public sealed record ExpiryPricingHoldUpdate(
    [property: Id(0)] DateOnly ExpiryDate,
    [property: Id(1)] double? Volatility,
    [property: Id(2)] double? RiskFreeRate,
    [property: Id(3)] double? DividendYield);
