namespace Gateway.OptionChainStreaming;

public sealed record OptionChainBoard(
    string UnderlyingSymbol,
    string ExpiryDate,
    long Sequence,
    long ValuedAtUnixMilliseconds,
    double SpotPrice,
    long SpotQuotedAtUnixMilliseconds,
    long PricingParametersVersion,
    double ModelVolatility,
    double Forward,
    bool IsSpotStale,
    bool IsExpired,
    OptionChainComposition Composition,
    double[][] Measures);
