namespace PricingParameters.Entities;

public enum PricingParametersOrigin
{
    Trader,
    Calibration,
}

public sealed record PricingParametersAuthor(PricingParametersOrigin Origin, string Name)
{
    public const int MaximumNameLength = 128;

    public static PricingParametersAuthor Unattributed { get; } = new(PricingParametersOrigin.Trader, "unattributed");

    public static PricingParametersAuthor TraderNamed(string name) =>
        new(PricingParametersOrigin.Trader, string.IsNullOrWhiteSpace(name) ? Unattributed.Name : name.Trim()[..Math.Min(name.Trim().Length, MaximumNameLength)]);

    public static PricingParametersAuthor CalibrationFrom(string sources) => new(PricingParametersOrigin.Calibration, sources);
}

public readonly record struct PricingParametersHold(bool ForcesVolatility, bool ForcesCarry)
{
    public static PricingParametersHold None => default;

    public bool ForcesAnything => ForcesVolatility || ForcesCarry;
}

public sealed record PricingParametersRevision(
    string UnderlyingSymbol,
    long Version,
    double Volatility,
    double RiskFreeRate,
    double DividendYield,
    bool ForcesVolatility,
    bool ForcesCarry,
    PricingParametersOrigin Origin,
    string ChangedBy,
    DateTimeOffset ChangedAt,
    string? Reason = null);
