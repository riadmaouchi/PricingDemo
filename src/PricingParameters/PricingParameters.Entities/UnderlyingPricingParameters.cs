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

    public string? ChangeReason { get; private set; }

    public bool WasLargeChange { get; private set; }

    public PricingParametersHold Hold => new(ForcesVolatility, ForcesCarry);

    public IReadOnlyList<ExpiryPricingHold> ExpiryHolds { get; private set; } = [];

    public PricingParametersRevision LatestRevision =>
        new(UnderlyingSymbol, Version, Volatility, RiskFreeRate, DividendYield, ForcesVolatility, ForcesCarry, Origin, ChangedBy, UpdatedAt, ChangeReason);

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
        defined.Attribute(hold, author ?? PricingParametersAuthor.Unattributed, null);
        return PricingParametersChangeResult.Changed(defined);
    }

    public PricingParametersChangeResult Revise(
        double volatility,
        double riskFreeRate,
        double dividendYield,
        long expectedVersion,
        DateTimeOffset revisedAt,
        PricingParametersHold hold = default,
        PricingParametersAuthor? author = null,
        string? reason = null,
        PricingParametersChangePolicy? policy = null)
    {
        if (expectedVersion != Version)
        {
            return PricingParametersChangeResult.Rejected(PricingParametersRejection.VersionConflict);
        }

        if (FindRangeViolation(volatility, riskFreeRate, dividendYield) is { } violation)
        {
            return PricingParametersChangeResult.Rejected(violation);
        }

        var changedBy = author ?? PricingParametersAuthor.Unattributed;
        var current = (Volatility, RiskFreeRate, DividendYield);
        var next = (volatility, riskFreeRate, dividendYield);
        var guards = changedBy.Origin == PricingParametersOrigin.Trader ? policy ?? PricingParametersChangePolicy.Default : null;
        if (guards?.RefusalOf(current, next, reason) is { } refusal)
        {
            return PricingParametersChangeResult.Rejected(refusal);
        }

        WasLargeChange = guards?.IsLarge(current, next) ?? false;
        Volatility = volatility;
        RiskFreeRate = riskFreeRate;
        DividendYield = dividendYield;
        Version++;
        UpdatedAt = revisedAt;
        Attribute(hold, changedBy, string.IsNullOrWhiteSpace(reason) ? null : reason.Trim());
        return PricingParametersChangeResult.Changed(this);
    }

    public PricingParametersChangeResult HoldExpiry(
        ExpiryPricingHold hold,
        long expectedVersion,
        DateTimeOffset heldAt,
        PricingParametersAuthor? author = null,
        string? reason = null,
        PricingParametersChangePolicy? policy = null)
    {
        if (expectedVersion != Version)
        {
            return PricingParametersChangeResult.Rejected(PricingParametersRejection.VersionConflict);
        }

        if (hold.HoldsNothing || (hold.RiskFreeRate is null) != (hold.DividendYield is null))
        {
            return PricingParametersChangeResult.Rejected(PricingParametersRejection.ExpiryHoldIncomplete);
        }

        var held = hold.Over(Volatility, RiskFreeRate, DividendYield);
        if (FindRangeViolation(held.Volatility, held.RiskFreeRate, held.DividendYield) is { } violation)
        {
            return PricingParametersChangeResult.Rejected(violation);
        }

        var changedBy = author ?? PricingParametersAuthor.Unattributed;
        var current = HoldOf(hold.ExpiryDate)?.Over(Volatility, RiskFreeRate, DividendYield) ?? (Volatility, RiskFreeRate, DividendYield);
        var guards = changedBy.Origin == PricingParametersOrigin.Trader ? policy ?? PricingParametersChangePolicy.Default : null;
        if (guards?.RefusalOf(current, held, reason) is { } refusal)
        {
            return PricingParametersChangeResult.Rejected(refusal);
        }

        WasLargeChange = guards?.IsLarge(current, held) ?? false;
        ExpiryHolds = [.. ExpiryHolds.Where(existing => existing.ExpiryDate != hold.ExpiryDate && existing.ExpiryDate >= DateOnly.FromDateTime(heldAt.UtcDateTime)), hold];
        Changed(heldAt, changedBy, reason);
        return PricingParametersChangeResult.Changed(this);
    }

    public PricingParametersChangeResult ReleaseExpiry(DateOnly expiryDate, long expectedVersion, DateTimeOffset releasedAt, PricingParametersAuthor? author = null)
    {
        if (expectedVersion != Version)
        {
            return PricingParametersChangeResult.Rejected(PricingParametersRejection.VersionConflict);
        }

        WasLargeChange = false;
        ExpiryHolds = [.. ExpiryHolds.Where(existing => existing.ExpiryDate != expiryDate)];
        Changed(releasedAt, author ?? PricingParametersAuthor.Unattributed, null);
        return PricingParametersChangeResult.Changed(this);
    }

    public ExpiryPricingHold? HoldOf(DateOnly expiryDate) => ExpiryHolds.FirstOrDefault(hold => hold.ExpiryDate == expiryDate);

    private void Changed(DateTimeOffset changedAt, PricingParametersAuthor author, string? reason)
    {
        Version++;
        UpdatedAt = changedAt;
        ChangeReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        Origin = author.Origin;
        ChangedBy = author.Name;
    }

    public (double Volatility, double RiskFreeRate, double DividendYield)? CalibratedKeepingWhatIsForced(double calibratedVolatility, double calibratedRiskFreeRate) =>
        Hold switch
        {
            { ForcesVolatility: true, ForcesCarry: true } => null,
            { ForcesVolatility: true } => (Volatility, calibratedRiskFreeRate, DividendYield),
            { ForcesCarry: true } => (calibratedVolatility, RiskFreeRate, DividendYield),
            _ => (calibratedVolatility, calibratedRiskFreeRate, DividendYield),
        };

    private void Attribute(PricingParametersHold hold, PricingParametersAuthor author, string? reason)
    {
        ChangeReason = reason;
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
