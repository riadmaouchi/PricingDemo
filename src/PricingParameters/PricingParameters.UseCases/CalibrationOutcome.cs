using PricingParameters.Entities;

namespace PricingParameters.UseCases;

public sealed record CalibrationOutcome(string UnderlyingSymbol, PricingParametersChangeResult? Change, string? MissingMarketData)
{
    public bool IsForcedByTheDesk { get; init; }
}
