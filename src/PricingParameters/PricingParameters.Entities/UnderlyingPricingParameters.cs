namespace PricingParameters.Entities;

public sealed class UnderlyingPricingParameters
{
    public const double MinimumVolatility = 0.0001;
    public const double MaximumVolatility = 5.0;
    public const double MinimumRate = -0.1;
    public const double MaximumRate = 1.0;

    private UnderlyingPricingParameters(string underlyingSymbol, double volatility, double riskFreeRate, double dividendYield, long version, DateTimeOffset updatedAt)
    {
        UnderlyingSymbol = underlyingSymbol;
        Volatility = volatility;
        RiskFreeRate = riskFreeRate;
        DividendYield = dividendYield;
        Version = version;
        UpdatedAt = updatedAt;
        ChangedBy = PricingParametersAuthor.Unattributed.Name;
    }

    public string UnderlyingSymbol { get; }

    public double Volatility { get; private set; }

    public double RiskFreeRate { get; private set; }

    public double DividendYield { get; private set; }

    public long Version { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public bool ForcesVolatility { get; private set; }

    public bool ForcesCarry { get; private set; }

    public PricingParametersOrigin Origin { get; private set; }

    public string ChangedBy { get; private set; }

    public PricingParametersHold Hold => new(ForcesVolatility, ForcesCarry);

    public PricingParametersRevision LatestRevision =>
        new(UnderlyingSymbol, Version, Volatility, RiskFreeRate, DividendYield, ForcesVolatility, ForcesCarry, Origin, ChangedBy, UpdatedAt);

    public static PricingParametersChangeResult Define(
        string underlyingSymbol,
        double volatility,
        double riskFreeRate,
        double dividendYield,
        DateTimeOffset definedAt,
        PricingParametersHold hold = default,
        PricingParametersAuthor? author = null)
    {
        if (string.IsNullOrWhiteSpace(underlyingSymbol))
        {
            return PricingParametersChangeResult.Rejected(PricingParametersRejection.UnderlyingSymbolMissing);
        }

        if (FindRangeViolation(volatility, riskFreeRate, dividendYield) is { } violation)
        {
            return PricingParametersChangeResult.Rejected(violation);
        }

        var defined = new UnderlyingPricingParameters(NormalizeUnderlyingSymbol(underlyingSymbol), volatility, riskFreeRate, dividendYield, 1, definedAt);
        defined.Attribute(hold, author ?? PricingParametersAuthor.Unattributed);
        return PricingParametersChangeResult.Changed(defined);
    }

    public PricingParametersChangeResult Revise(
        double volatility,
        double riskFreeRate,
        double dividendYield,
        long expectedVersion,
        DateTimeOffset revisedAt,
        PricingParametersHold hold = default,
        PricingParametersAuthor? author = null)
    {
        if (expectedVersion != Version)
        {
            return PricingParametersChangeResult.Rejected(PricingParametersRejection.VersionConflict);
        }

        if (FindRangeViolation(volatility, riskFreeRate, dividendYield) is { } violation)
        {
            return PricingParametersChangeResult.Rejected(violation);
        }

        Volatility = volatility;
        RiskFreeRate = riskFreeRate;
        DividendYield = dividendYield;
        Version++;
        UpdatedAt = revisedAt;
        Attribute(hold, author ?? PricingParametersAuthor.Unattributed);
        return PricingParametersChangeResult.Changed(this);
    }

    public (double Volatility, double RiskFreeRate, double DividendYield)? CalibratedKeepingWhatIsForced(double calibratedVolatility, double calibratedRiskFreeRate) =>
        Hold switch
        {
            { ForcesVolatility: true, ForcesCarry: true } => null,
            { ForcesVolatility: true } => (Volatility, calibratedRiskFreeRate, DividendYield),
            { ForcesCarry: true } => (calibratedVolatility, RiskFreeRate, DividendYield),
            _ => (calibratedVolatility, calibratedRiskFreeRate, DividendYield),
        };

    private void Attribute(PricingParametersHold hold, PricingParametersAuthor author)
    {
        ForcesVolatility = hold.ForcesVolatility;
        ForcesCarry = hold.ForcesCarry;
        Origin = author.Origin;
        ChangedBy = author.Name;
    }

    public static string NormalizeUnderlyingSymbol(string underlyingSymbol) => underlyingSymbol.Trim().ToUpperInvariant();

    private static PricingParametersRejection? FindRangeViolation(double volatility, double riskFreeRate, double dividendYield) =>
        (volatility, riskFreeRate, dividendYield) switch
        {
            _ when !double.IsFinite(volatility) || volatility < MinimumVolatility || volatility > MaximumVolatility => PricingParametersRejection.VolatilityOutOfRange,
            _ when !double.IsFinite(riskFreeRate) || riskFreeRate < MinimumRate || riskFreeRate > MaximumRate => PricingParametersRejection.RiskFreeRateOutOfRange,
            _ when !double.IsFinite(dividendYield) || dividendYield < MinimumRate || dividendYield > MaximumRate => PricingParametersRejection.DividendYieldOutOfRange,
            _ => null,
        };
}
