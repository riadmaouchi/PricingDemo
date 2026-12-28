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

    public static IReadOnlyList<(string Token, string ReferenceCurrency)> Followed { get; } = [("USDC", Dollar), ("USDT", Dollar), ("EURC", "EUR")];

    public double? Deviation => PriceInReference - 1;

    public static StablecoinPeg Of(string token, string referenceCurrency, SpotQuote? tokenInDollars, SpotQuote? referenceInDollars)
    {
        if (tokenInDollars is not { } quoted || referenceInDollars is not { Price: > 0 } reference)
        {
            return new StablecoinPeg(token, referenceCurrency, null, null, PegStatus.Unknown);
        }

        var price = quoted.Price / reference.Price;
        return new StablecoinPeg(token, referenceCurrency, price, quoted.QuotedAt < reference.QuotedAt ? quoted.QuotedAt : reference.QuotedAt, StatusOf(Math.Abs(price - 1)));
    }

    private static PegStatus StatusOf(double deviation) => deviation switch
    {
        > LostDeviation => PegStatus.Lost,
        > StrainedDeviation => PegStatus.Strained,
        _ => PegStatus.Held,
    };
}
