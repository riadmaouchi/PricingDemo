namespace Pricing.Contracts;

[GenerateSerializer]
[Immutable]
[Alias("Pricing.OptionChainTheoreticalValuesUpdate")]
public sealed record OptionChainTheoreticalValuesUpdate(
    [property: Id(0)] string UnderlyingSymbol,
    [property: Id(1)] DateOnly ExpiryDate,
    [property: Id(2)] long Sequence,
    [property: Id(3)] DateTimeOffset ValuedAt,
    [property: Id(4)] double SpotPrice,
    [property: Id(5)] DateTimeOffset SpotQuotedAt,
    [property: Id(6)] long PricingParametersVersion,
    [property: Id(7)] bool IsSpotStale,
    [property: Id(8)] bool IsExpired,
    [property: Id(9)] OptionTheoreticalValueColumns Values,
    [property: Id(10)] double ModelVolatility,
    [property: Id(11)] double Forward,
    [property: Id(12)] string? VolatilitySource = null,
    [property: Id(13)] string? CarrySource = null,
    [property: Id(14)] double DeskAtTheMoneyShift = 0,
    [property: Id(15)] double DeskSkewShift = 0,
    [property: Id(16)] long DeskMarksVersion = 0);
