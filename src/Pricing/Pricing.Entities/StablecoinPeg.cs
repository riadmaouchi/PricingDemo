namespace Pricing.Entities;

public enum PegStatus
{
    Unknown,
    Held,
    Strained,
    Lost,
}

public sealed record StablecoinPeg(string Token, string ReferenceCurrency, double? PriceInReference, DateTimeOffset? QuotedAt, PegStatus Status)
{
    public const string Dollar = "USD";

    public const double StrainedDeviation = 0.0025;

    public const double LostDeviation = StablecoinBasis.MaximumDepeg;

    private const int DecimalsCompared = 6;

    public static IReadOnlyList<(string Token, string ReferenceCurrency)> Followed => [("USDC", Dollar), ("USDT", Dollar), ("EURC", "EUR")];

    public double? Deviation => PriceInReference - 1;

    public static StablecoinPeg Of(string token, string referenceCurrency, SpotQuote? tokenInDollars, SpotQuote? referenceInDollars)
    {
        if (tokenInDollars is not { } quoted || referenceInDollars is not { Price: > 0 } reference)
        {
            return new StablecoinPeg(token, referenceCurrency, null, null, PegStatus.Unknown);
        }

        var price = quoted.Price / reference.Price;
        DateTimeOffset[] quotedAt = [quoted.QuotedAt, reference.QuotedAt];
        return new StablecoinPeg(token, referenceCurrency, price, quotedAt.Min(), StatusOf(Math.Round(Math.Abs(price - 1), DecimalsCompared)));
    }

    private static PegStatus StatusOf(double deviation) => deviation switch
    {
        > LostDeviation => PegStatus.Lost,
        > StrainedDeviation => PegStatus.Strained,
        _ => PegStatus.Held,
    };
}
