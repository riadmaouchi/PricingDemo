using Pricing.Entities;

namespace Pricing.UseCases;

public sealed record OptionChainTheoreticalValues(
    OptionChainKey Chain,
    long Sequence,
    DateTimeOffset ValuedAt,
    SpotQuote Spot,
    long PricingParametersVersion,
    bool IsSpotStale,
    bool IsExpired);
