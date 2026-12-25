using Quoting.UseCases;

namespace Quoting.Backtester;

public sealed record QuotingRulesStudyRequest(
    string? UnderlyingSymbol,
    DateOnly FirstDay,
    DateOnly LastDay,
    IReadOnlyList<QuotingRulesSettingRequest?>? Settings,
    IReadOnlyDictionary<string, string>? ClientTiers = null,
    int ClientReactionMilliseconds = QuotingRulesComparisonRequest.UsualClientReactionInMilliseconds);

public sealed record StudiedDayResponse(
    DateOnly Day,
    int RecordedRequests,
    int WithoutATrade,
    int WithoutAMarket,
    int PartsTooBusyToReplay,
    bool IsUnanswered,
    IReadOnlyList<ComparedQuotingRulesResponse> Settings)
{
    public static StudiedDayResponse Of(StudiedDay day) => new(
        day.Day,
        day.RecordedRequests,
        day.WithoutATrade,
        day.WithoutAMarket,
        day.PartsTooBusyToReplay,
        day.IsUnanswered,
        [.. day.Settings.Select(ComparedQuotingRulesResponse.Of)]);
}

public sealed record StudiedQuotingRulesResponse(IReadOnlyList<QuotingRuleRequest> Rules, ComparedQuotingRulesResponse Total);

public sealed record QuotingRulesStudyResponse(
    Guid Id,
    string UnderlyingSymbol,
    DateTimeOffset AskedAt,
    DateOnly FirstDay,
    DateOnly LastDay,
    bool IsFinished,
    IReadOnlyList<StudiedDayResponse> Days,
    IReadOnlyList<StudiedQuotingRulesResponse> Settings)
{
    public static QuotingRulesStudyResponse Of(QuotingRulesStudy study, IReadOnlyList<StudiedDay> days) => new(
        study.Id,
        study.UnderlyingSymbol,
        study.AskedAt,
        study.FirstDay,
        study.LastDay,
        days.Select(day => day.Day).ToHashSet().IsSupersetOf(study.Days),
        [.. days.Select(StudiedDayResponse.Of)],
        [.. study.Settings.Select((setting, position) => new StudiedQuotingRulesResponse(
            [.. setting.Rules.Select(QuotingRuleRequest.Of)],
            ComparedQuotingRulesResponse.Of(days.Where(day => !day.IsUnanswered).Aggregate(ReplayedRules.Nothing, (total, day) => total.Plus(day.Settings[position])))))]);
}
