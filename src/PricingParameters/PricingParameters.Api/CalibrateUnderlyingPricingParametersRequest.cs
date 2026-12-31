namespace PricingParameters.Api;

public sealed record CalibrateUnderlyingPricingParametersRequest(IReadOnlyList<string?>? UnderlyingSymbols);
