namespace Quoting.UseCases;

public interface IQuotingRulesStudies
{
    Task KeepAsync(QuotingRulesStudy study);

    Task<QuotingRulesStudy?> FindAsync(Guid studyId);

    Task<IReadOnlyList<QuotingRulesStudy>> LatestOfAsync(string trader);

    Task<IReadOnlyList<QuotingRulesStudy>> UnfinishedAsync();

    Task<IReadOnlyList<StudiedDay>> DaysOfAsync(Guid studyId);

    Task<IAsyncDisposable?> TryClaimAsync(Guid studyId, DateOnly day, TimeSpan longest);

    Task<long> CountAttemptAsync(Guid studyId, DateOnly day);

    Task KeepDayAsync(Guid studyId, StudiedDay day);

    Task FinishAsync(Guid studyId);
}
