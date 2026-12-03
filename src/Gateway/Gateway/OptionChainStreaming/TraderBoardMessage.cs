namespace Gateway.OptionChainStreaming;

public sealed record TraderBoardMessage(
    TraderBoardMessageKind Kind,
    long Sequence,
    long BaseSequence,
    string UnderlyingSymbol,
    string ExpiryDate,
    long ValuedAtUnixMilliseconds,
    double SpotPrice,
    long SpotQuotedAtUnixMilliseconds,
    long PricingParametersVersion,
    double ModelVolatility,
    double Forward,
    bool IsSpotStale,
    bool IsExpired,
    OptionChainComposition? Composition,
    string[]? MeasureNames,
    int[] ChangedOptionIndices,
    double[][] Measures,
    string[]? VenueNames = null)
{
    public double[] MeasureNamed(string name) => Measures[TraderBoardMeasures.IndexOf(name)];
}
