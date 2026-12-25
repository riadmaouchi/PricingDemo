using System.Text.Json;
using Quoting.UseCases;

namespace Quoting.Backtester.Tests;

public sealed class StudiesInMemory : IQuotingRulesStudies
{
    private readonly Dictionary<Guid, string> studies = [];
    private readonly HashSet<Guid> unfinished = [];
    private readonly Dictionary<(Guid, DateOnly), string> days = [];
    private readonly Dictionary<(Guid, DateOnly), long> attempts = [];

    public HashSet<(Guid StudyId, DateOnly Day)> Claimed { get; } = [];

    public Task KeepAsync(QuotingRulesStudy study)
    {
        studies[study.Id] = JsonSerializer.Serialize(study);
        unfinished.Add(study.Id);
        return Task.CompletedTask;
    }

    public Task<QuotingRulesStudy?> FindAsync(Guid studyId) =>
        Task.FromResult(studies.TryGetValue(studyId, out var study) ? JsonSerializer.Deserialize<QuotingRulesStudy>(study) : null);

    public Task<IReadOnlyList<QuotingRulesStudy>> LatestOfAsync(string trader) =>
        Task.FromResult<IReadOnlyList<QuotingRulesStudy>>([.. studies.Values.Select(study => JsonSerializer.Deserialize<QuotingRulesStudy>(study)!).Where(study => study.Trader == trader).OrderByDescending(study => study.AskedAt)]);

    public Task<IReadOnlyList<QuotingRulesStudy>> UnfinishedAsync() =>
        Task.FromResult<IReadOnlyList<QuotingRulesStudy>>([.. unfinished.Select(studyId => JsonSerializer.Deserialize<QuotingRulesStudy>(studies[studyId])!)]);

    public Task<IReadOnlyList<StudiedDay>> DaysOfAsync(Guid studyId) =>
        Task.FromResult<IReadOnlyList<StudiedDay>>([.. days.Where(day => day.Key.Item1 == studyId).Select(day => JsonSerializer.Deserialize<StudiedDay>(day.Value)!).OrderBy(day => day.Day)]);

    public Task<IAsyncDisposable?> TryClaimAsync(Guid studyId, DateOnly day, TimeSpan longest) =>
        Task.FromResult<IAsyncDisposable?>(Claimed.Add((studyId, day)) ? new Claim(() => Claimed.Remove((studyId, day))) : null);

    public Task<long> CountAttemptAsync(Guid studyId, DateOnly day) =>
        Task.FromResult(attempts[(studyId, day)] = attempts.GetValueOrDefault((studyId, day)) + 1);

    public Task KeepDayAsync(Guid studyId, StudiedDay day)
    {
        days[(studyId, day.Day)] = JsonSerializer.Serialize(day);
        return Task.CompletedTask;
    }

    public Task FinishAsync(Guid studyId)
    {
        unfinished.Remove(studyId);
        return Task.CompletedTask;
    }

    private sealed class Claim(Action release) : IAsyncDisposable
    {
        public ValueTask DisposeAsync()
        {
            release();
            return ValueTask.CompletedTask;
        }
    }
}
