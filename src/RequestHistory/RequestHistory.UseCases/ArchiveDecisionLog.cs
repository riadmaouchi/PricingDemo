using System.Text;
using RequestHistory.Entities;

namespace RequestHistory.UseCases;

public interface IDecisionLogArchive
{
    Task<IReadOnlyList<string>> PathsOfAsync(DateOnly day, CancellationToken cancellationToken);

    Task<bool> KeepAsync(DecisionLogFile file, ReadOnlyMemory<byte> content, CancellationToken cancellationToken);
}

public enum DecisionLogOutcome
{
    Archived,
    Completed,
    AlreadyArchived,
}

public sealed record ArchivedDecisionLog(DecisionLogFile File, DecisionLogOutcome Outcome);

public sealed class ArchiveDecisionLog(ExportDecisionAudit audit, ExportDeskDecisions deskDecisions, IDecisionLogArchive archive, TimeProvider timeProvider)
{
    public async Task<IReadOnlyList<ArchivedDecisionLog>> ArchiveFinishedDaysAsync(int daysToCatchUp, CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        var archived = new List<ArchivedDecisionLog>();
        for (var daysAgo = daysToCatchUp; daysAgo >= 1; daysAgo--)
        {
            var day = today.AddDays(-daysAgo);
            var midnight = new DateTimeOffset(day, TimeOnly.MinValue, TimeSpan.Zero);
            var nextMidnight = midnight.AddDays(1);
            archived.Add(await ArchiveAsync(day, DecisionLogSubject.SettledRequests, audit.LinesAsync(midnight, nextMidnight, cancellationToken), cancellationToken));
            archived.Add(await ArchiveAsync(day, DecisionLogSubject.Desk, deskDecisions.LinesAsync(midnight, nextMidnight, cancellationToken), cancellationToken));
        }

        return archived;
    }

    private async Task<ArchivedDecisionLog> ArchiveAsync(DateOnly day, DecisionLogSubject subject, IAsyncEnumerable<string> lines, CancellationToken cancellationToken)
    {
        var content = await ContentOfAsync(lines, cancellationToken);
        var file = DecisionLogFile.Of(day, content, subject);
        var kept = (await archive.PathsOfAsync(day, cancellationToken)).Where(file.IsBeside).ToArray();
        if (kept.Contains(file.RelativePath) || !await archive.KeepAsync(file, content, cancellationToken))
        {
            return new ArchivedDecisionLog(file, DecisionLogOutcome.AlreadyArchived);
        }

        return new ArchivedDecisionLog(file, kept.Length == 0 ? DecisionLogOutcome.Archived : DecisionLogOutcome.Completed);
    }

    private static async Task<byte[]> ContentOfAsync(IAsyncEnumerable<string> lines, CancellationToken cancellationToken)
    {
        var content = new StringBuilder();
        await foreach (var line in lines.WithCancellation(cancellationToken))
        {
            content.Append(line).Append('\n');
        }

        return Encoding.UTF8.GetBytes(content.ToString());
    }
}
