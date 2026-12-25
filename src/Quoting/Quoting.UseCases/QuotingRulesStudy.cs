using Quoting.Entities;

namespace Quoting.UseCases;

public sealed record QuotingRulesStudy(
    Guid Id,
    string Trader,
    DateTimeOffset AskedAt,
    string UnderlyingSymbol,
    DateOnly FirstDay,
    DateOnly LastDay,
    TimeSpan ClientReaction,
    ClientTiers Tiers,
    IReadOnlyList<AutoPricingRules> Settings)
{
    public IEnumerable<DateOnly> Days => Enumerable.Range(0, LastDay.DayNumber - FirstDay.DayNumber + 1).Select(FirstDay.AddDays);
}

public sealed record StudiedDay(
    DateOnly Day,
    int RecordedRequests,
    int WithoutATrade,
    int WithoutAMarket,
    int PartsTooBusyToReplay,
    IReadOnlyList<ReplayedRules> Settings,
    bool IsUnanswered = false)
{
    public static StudiedDay Unanswered(DateOnly day) => new(day, 0, 0, 0, 0, [], IsUnanswered: true);
}

public sealed record ReplayedRules(
    int Requests,
    int Trades,
    int RefusedHits,
    int PartialFills,
    decimal EdgeInDollars,
    IReadOnlyDictionary<long, decimal> MarkOutInDollarsByHorizon,
    decimal PeakDollarDelta,
    decimal PeakVegaPerVolatilityPoint,
    IReadOnlyDictionary<RiskRefusal, int> RiskRefusals)
{
    public static readonly ReplayedRules Nothing = new(0, 0, 0, 0, 0m, new Dictionary<long, decimal>(), 0m, 0m, new Dictionary<RiskRefusal, int>());

    public decimal? HitRatio => Requests == 0 ? null : (decimal)Trades / Requests;

    public static ReplayedRules Of(QuoteBacktestReport report) => new(
        report.Requests,
        report.Trades.Count,
        report.RefusedHits,
        report.PartialFills,
        report.EdgeInDollars,
        report.MarkOutInDollarsByHorizon,
        report.PeakDollarDelta,
        report.PeakVegaPerVolatilityPoint,
        report.RiskRefusals);

    public ReplayedRules Plus(ReplayedRules other) => new(
        Requests + other.Requests,
        Trades + other.Trades,
        RefusedHits + other.RefusedHits,
        PartialFills + other.PartialFills,
        EdgeInDollars + other.EdgeInDollars,
        MarkOutInDollarsByHorizon.Concat(other.MarkOutInDollarsByHorizon).GroupBy(horizon => horizon.Key).ToDictionary(horizon => horizon.Key, horizon => horizon.Sum(markOut => markOut.Value)),
        Math.Max(PeakDollarDelta, other.PeakDollarDelta),
        Math.Max(PeakVegaPerVolatilityPoint, other.PeakVegaPerVolatilityPoint),
        RiskRefusals.Concat(other.RiskRefusals).GroupBy(refusal => refusal.Key).ToDictionary(refusal => refusal.Key, refusal => refusal.Sum(refused => refused.Value)));
}
