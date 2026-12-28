using Pricing.Contracts;

namespace Gateway.OptionChainStreaming;

public sealed record StablecoinPegMessage(
    string Token,
    string ReferenceCurrency,
    double? PriceInReference,
    double? Deviation,
    long? QuotedAtUnixMilliseconds,
    string Status)
{
    public static StablecoinPegMessage Of(StablecoinPegReading peg) =>
        new(peg.Token, peg.ReferenceCurrency, peg.PriceInReference, peg.Deviation, peg.QuotedAt?.ToUnixTimeMilliseconds(), peg.Status);
}
