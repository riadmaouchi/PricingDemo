namespace PricingParameters.Api;

public sealed record CalibrationOutcomeResponse(string UnderlyingSymbol, bool IsCalibrated, string? Rejection, string? MissingMarketData);
