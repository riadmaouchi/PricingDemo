using System.Globalization;

namespace PricingParameters.Entities;

public sealed record TraderPricingDecision(
    string Kind,
    string UnderlyingSymbol,
    DateOnly? ExpiryDate,
    string Before,
    string After,
    string DecidedBy,
    DateTimeOffset DecidedAt,
    string? Reason)
{
    public const string ParametersChanged = "PricingParametersChanged";
    public const string ExpiryHeld = "ExpiryParametersHeld";
    public const string ExpiryReleased = "ExpiryParametersReleased";
    public const string NothingHeld = "as the underlying";

    public static TraderPricingDecision? OfChange(PricingParametersRevision? before, PricingParametersRevision after) =>
        after.Origin == PricingParametersOrigin.Trader
            ? Of(after, ParametersChanged, null, before is null ? string.Empty : TermsOf(before), TermsOf(after))
            : null;

    public static TraderPricingDecision? OfExpiry(DateOnly expiryDate, ExpiryPricingHold? before, ExpiryPricingHold? after, PricingParametersRevision revision) =>
        revision.Origin == PricingParametersOrigin.Trader
            ? Of(revision, after is null ? ExpiryReleased : ExpiryHeld, expiryDate, TermsOf(before), TermsOf(after))
            : null;

    private static TraderPricingDecision Of(PricingParametersRevision revision, string kind, DateOnly? expiryDate, string before, string after) =>
        new(kind, revision.UnderlyingSymbol, expiryDate, before, after, revision.ChangedBy, revision.ChangedAt, revision.Reason);

    private static string TermsOf(PricingParametersRevision revision) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"volatility {revision.Volatility}{ForcedMark(revision.ForcesVolatility)}; rate {revision.RiskFreeRate}; dividend {revision.DividendYield}{ForcedMark(revision.ForcesCarry)}");

    private static string TermsOf(ExpiryPricingHold? hold)
    {
        var terms = new[] { ("volatility", hold?.Volatility), ("rate", hold?.RiskFreeRate), ("dividend", hold?.DividendYield) }
            .Where(term => term.Item2 is not null)
            .Select(term => string.Create(CultureInfo.InvariantCulture, $"{term.Item1} {term.Item2}"));
        return string.Join("; ", terms) is { Length: > 0 } held ? held : NothingHeld;
    }

    private static string ForcedMark(bool isForced) => isForced ? " forced" : string.Empty;
}
