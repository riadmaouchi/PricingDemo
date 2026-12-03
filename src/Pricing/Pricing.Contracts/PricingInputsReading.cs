namespace Pricing.Contracts;

[GenerateSerializer]
[Immutable]
[Alias("Pricing.PricingInputsReading")]
public sealed record PricingInputsReading(
    [property: Id(0)] long ParametersVersion,
    [property: Id(1)] double ParametersVolatility,
    [property: Id(2)] double ParametersRiskFreeRate,
    [property: Id(3)] double ParametersDividendYield,
    [property: Id(4)] bool ForcesVolatility,
    [property: Id(5)] bool ForcesCarry,
    [property: Id(6)] double SpotPrice,
    [property: Id(7)] double YearsToExpiry,
    [property: Id(8)] double Forward,
    [property: Id(9)] string VolatilitySource,
    [property: Id(10)] int SmileStrikes,
    [property: Id(11)] double AtTheMoneyVolatility,
    [property: Id(12)] string CarrySource,
    [property: Id(13)] int PairedStrikes,
    [property: Id(14)] double RiskFreeRate,
    [property: Id(15)] double DividendYield,
    [property: Id(16)] double DiscountFactor,
    [property: Id(17)] int FuturesVenues = 0);
