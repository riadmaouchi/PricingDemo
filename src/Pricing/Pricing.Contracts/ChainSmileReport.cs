namespace Pricing.Contracts;

[GenerateSerializer]
[Immutable]
[Alias("Pricing.ChainSmileReport")]
public sealed record ChainSmileReport(
    [property: Id(0)] DateTimeOffset ValuedAt,
    [property: Id(1)] double YearsToExpiry,
    [property: Id(2)] double Forward,
    [property: Id(3)] double Level,
    [property: Id(4)] double WingSlope,
    [property: Id(5)] double Skew,
    [property: Id(6)] double Shift,
    [property: Id(7)] double Curvature,
    [property: Id(8)] double RootMeanSquareError,
    [property: Id(9)] double[] Strikes,
    [property: Id(10)] double[] Volatilities,
    [property: Id(11)] double[] Weights,
    [property: Id(12)] double[]? BidVolatilities = null,
    [property: Id(13)] double[]? AskVolatilities = null);
