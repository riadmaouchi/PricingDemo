namespace Quoting.UseCases;

public sealed class StudyQuotingRules(IQuotingRulesStudies studies, CompareQuotingRules compareQuotingRules, TimeProvider timeProvider)
{
    public const int MostAttempts = 5;

    public static readonly TimeSpan LongestDay = TimeSpan.FromMinutes(20);
    public static readonly TimeSpan ShortestPart = TimeSpan.FromMinutes(10);

    public async Task<int> AdvanceAsync(CancellationToken cancellationToken)
    {
        var studied = 0;
        foreach (var study in await studies.UnfinishedAsync())
        {
            var known = (await studies.DaysOfAsync(study.Id)).Select(day => day.Day).ToHashSet();
            foreach (var day in study.Days.Where(day => !known.Contains(day)))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (await StudyOnceAsync(study, day, cancellationToken))
                {
                    studied++;
                }
            }

            if ((await studies.DaysOfAsync(study.Id)).Select(day => day.Day).ToHashSet().IsSupersetOf(study.Days))
            {
                await studies.FinishAsync(study.Id);
            }
        }

        return studied;
    }

    private async Task<bool> StudyOnceAsync(QuotingRulesStudy study, DateOnly day, CancellationToken cancellationToken)
    {
        await using var claim = await studies.TryClaimAsync(study.Id, day, LongestDay);
        if (claim is null || (await studies.DaysOfAsync(study.Id)).Any(studied => studied.Day == day))
        {
            return false;
        }

        if (await studies.CountAttemptAsync(study.Id, day) > MostAttempts)
        {
            await studies.KeepDayAsync(study.Id, StudiedDay.Unanswered(day));
            return true;
        }

        if (await ReplayWithinTheClaimAsync(study, day, cancellationToken) is not { } replayed)
        {
            return false;
        }

        await studies.KeepDayAsync(study.Id, replayed);
        return true;
    }

    private async Task<StudiedDay?> ReplayWithinTheClaimAsync(QuotingRulesStudy study, DateOnly day, CancellationToken cancellationToken)
    {
        using var endOfTheClaim = new CancellationTokenSource(LongestDay, timeProvider);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(endOfTheClaim.Token, cancellationToken);
        var from = new DateTimeOffset(day, TimeOnly.MinValue, TimeSpan.Zero);
        try
        {
            return await ReplayAsync(study, day, new ReplayedPeriod(from, from.AddDays(1)), either.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }

    private async Task<StudiedDay?> ReplayAsync(QuotingRulesStudy study, DateOnly day, ReplayedPeriod period, CancellationToken cancellationToken)
    {
        var comparison = await compareQuotingRules.RunAsync(
            new QuotingRulesToCompare(study.UnderlyingSymbol, period.From, period.Before, study.ClientReaction, study.Tiers, study.Settings),
            cancellationToken);
        if (comparison is null)
        {
            return null;
        }

        if (!comparison.IsTooLongToReplay)
        {
            return new StudiedDay(day, comparison.RecordedRequests, comparison.WithoutATrade, comparison.WithoutAMarket, 0, [.. comparison.Reports.Select(ReplayedRules.Of)]);
        }

        if (period.Duration <= ShortestPart)
        {
            return new StudiedDay(day, comparison.RecordedRequests, comparison.WithoutATrade, 0, 1, [.. study.Settings.Select(_ => ReplayedRules.Nothing)]);
        }

        var middle = period.From + (period.Duration / 2);
        return await ReplayAsync(study, day, period with { Before = middle }, cancellationToken) is { } earlier
            && await ReplayAsync(study, day, period with { From = middle }, cancellationToken) is { } later
            ? Joined(earlier, later)
            : null;
    }

    private static StudiedDay Joined(StudiedDay earlier, StudiedDay later) => new(
        earlier.Day,
        earlier.RecordedRequests + later.RecordedRequests,
        earlier.WithoutATrade + later.WithoutATrade,
        earlier.WithoutAMarket + later.WithoutAMarket,
        earlier.PartsTooBusyToReplay + later.PartsTooBusyToReplay,
        [.. earlier.Settings.Zip(later.Settings, (before, after) => before.Plus(after))]);
}
