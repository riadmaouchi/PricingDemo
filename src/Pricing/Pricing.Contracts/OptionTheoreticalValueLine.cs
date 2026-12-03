namespace Pricing.Contracts;

[GenerateSerializer]
[Immutable]
[Alias("Pricing.OptionTheoreticalValueLine")]
public readonly record struct OptionTheoreticalValueLine(
    [property: Id(0)] Guid OptionId,
    [property: Id(1)] OptionRightCode Right,
    [property: Id(2)] double Strike,
    [property: Id(3)] double TheoreticalValue,
    [property: Id(4)] double Delta,
    [property: Id(5)] double Gamma,
    [property: Id(6)] double Vega,
    [property: Id(7)] double Theta,
    [property: Id(8)] double Rho,
    [property: Id(9)] double BidPrice,
    [property: Id(10)] double AskPrice,
    [property: Id(11)] double BidImpliedVolatility,
    [property: Id(12)] double MidImpliedVolatility,
    [property: Id(13)] double AskImpliedVolatility,
    [property: Id(14)] double MarkImpliedVolatility,
    [property: Id(15)] double TickSize,
    [property: Id(16)] double BidAmount,
    [property: Id(17)] double AskAmount,
    [property: Id(18)] double ModelVolatility,
    [property: Id(19)] int BidVenue = -1,
    [property: Id(20)] int AskVenue = -1,
    [property: Id(21)] double DeskFairValue = double.NaN,
    [property: Id(22)] double DeskVolatility = double.NaN);
