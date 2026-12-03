namespace Pricing.Contracts;

[GenerateSerializer]
[Immutable]
[Alias("Pricing.VolatilityModelReading")]
public sealed record VolatilityModelReading(
    [property: Id(0)] string Model,
    [property: Id(1)] double VolatilityError,
    [property: Id(2)] double OutsideTheSpread,
    [property: Id(3)] double ShareWithinTheSpread,
    [property: Id(4)] int StaticArbitrages);

[GenerateSerializer]
[Immutable]
[Alias("Pricing.SurfaceSliceReading")]
public sealed record SurfaceSliceReading(
    [property: Id(0)] double YearsToExpiry,
    [property: Id(1)] double AtTheMoneyVolatility,
    [property: Id(2)] double Correlation,
    [property: Id(3)] double Curvature);

[GenerateSerializer]
[Immutable]
[Alias("Pricing.VolatilitySurfaceReading")]
public sealed record VolatilitySurfaceReading(
    [property: Id(0)] DateTimeOffset ComparedAt,
    [property: Id(1)] int Expiries,
    [property: Id(2)] int CalendarArbitragesBetweenSmiles,
    [property: Id(3)] int ExecutableCalendarArbitrages,
    [property: Id(4)] VolatilityModelReading[] Models,
    [property: Id(5)] SurfaceSliceReading[] Slices);

[GenerateSerializer]
[Immutable]
[Alias("Pricing.SurfaceVolatilityPoint")]
public sealed record SurfaceVolatilityPoint(
    [property: Id(0)] double StrikeOverForward,
    [property: Id(1)] double Volatility);

[GenerateSerializer]
[Immutable]
[Alias("Pricing.ForwardCurvePoint")]
public sealed record ForwardCurvePoint(
    [property: Id(0)] DateOnly ExpiryDate,
    [property: Id(1)] double YearsToExpiry,
    [property: Id(2)] double Carry,
    [property: Id(3)] double Forward,
    [property: Id(4)] int Venues,
    [property: Id(5)] int FuturesPrices);
