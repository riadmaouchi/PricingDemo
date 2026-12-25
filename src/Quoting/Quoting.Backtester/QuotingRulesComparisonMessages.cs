using Quoting.Entities;
using Quoting.UseCases;

namespace Quoting.Backtester;

public sealed record QuotingRuleRequest(
    int HalfSpreadInTicks,
    int SkewInTicks = 0,
    decimal MinimumQuantity = 0m,
    int MinimumEdgeInTicks = 0,
    double? MinimumAbsoluteDelta = null,
    double? MaximumAbsoluteDelta = null,
    string? ClientTier = null,
    int MaximumInventorySkewInTicks = 0,
    int MaximumVegaSkewInTicks = 0,
    string? UnderlyingSymbol = null)
{
    public AutoPricingRule ToRule() =>
        new(UnderlyingSymbol, MinimumQuantity, HalfSpreadInTicks, SkewInTicks, MinimumEdgeInTicks, MinimumAbsoluteDelta, MaximumAbsoluteDelta, ClientTier, MaximumInventorySkewInTicks, MaximumVegaSkewInTicks);

    public static QuotingRuleRequest Of(AutoPricingRule rule) => new(
        rule.HalfSpreadInTicks,
        rule.SkewInTicks,
        rule.MinimumQuantity,
        rule.MinimumEdgeInTicks,
        rule.MinimumAbsoluteDelta,
        rule.MaximumAbsoluteDelta,
        rule.ClientTier,
        rule.MaximumInventorySkewInTicks,
        rule.MaximumVegaSkewInTicks,
        rule.UnderlyingSymbol);
}

public sealed record QuotingRulesSettingRequest(IReadOnlyList<QuotingRuleRequest?>? Rules)
{
    public AutoPricingRules ToRules() => new([.. (Rules ?? []).OfType<QuotingRuleRequest>().Select(rule => rule.ToRule())]);
}

public sealed record QuotingRulesComparisonRequest(
    string? UnderlyingSymbol,
    DateTimeOffset From,
    DateTimeOffset Before,
    IReadOnlyList<QuotingRulesSettingRequest?>? Settings,
    IReadOnlyDictionary<string, string>? ClientTiers = null,
    int ClientReactionMilliseconds = QuotingRulesComparisonRequest.UsualClientReactionInMilliseconds)
{
    public const int UsualClientReactionInMilliseconds = 500;
}

public sealed record HorizonMarkOutResponse(long HorizonInMilliseconds, decimal Dollars);

public sealed record ComparedQuotingRulesResponse(
    int Trades,
    decimal? HitRatio,
    int RefusedHits,
    int PartialFills,
    decimal EdgeInDollars,
    IReadOnlyList<HorizonMarkOutResponse> MarkOuts,
    decimal PeakDollarDelta,
    decimal PeakVegaPerVolatilityPoint,
    IReadOnlyDictionary<string, int> RiskRefusals)
{
    public static ComparedQuotingRulesResponse Of(ReplayedRules replayed) => new(
        replayed.Trades,
        replayed.HitRatio,
        replayed.RefusedHits,
        replayed.PartialFills,
        replayed.EdgeInDollars,
        [.. replayed.MarkOutInDollarsByHorizon.OrderBy(horizon => horizon.Key).Select(horizon => new HorizonMarkOutResponse(horizon.Key, horizon.Value))],
        replayed.PeakDollarDelta,
        replayed.PeakVegaPerVolatilityPoint,
        replayed.RiskRefusals.ToDictionary(refusal => refusal.Key.ToString(), refusal => refusal.Value));
}

public sealed record QuotingRulesComparisonResponse(
    string UnderlyingSymbol,
    int RecordedRequests,
    int WithoutATrade,
    int WithoutAMarket,
    int ReplayedRequests,
    IReadOnlyList<ComparedQuotingRulesResponse> Settings)
{
    public static QuotingRulesComparisonResponse Of(string underlyingSymbol, QuotingRulesComparison comparison) => new(
        underlyingSymbol,
        comparison.RecordedRequests,
        comparison.WithoutATrade,
        comparison.WithoutAMarket,
        comparison.RecordedRequests - comparison.WithoutATrade - comparison.WithoutAMarket,
        [.. comparison.Reports.Select(report => ComparedQuotingRulesResponse.Of(ReplayedRules.Of(report)))]);
}
