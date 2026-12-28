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

public sealed class ArchiveDecisionLog(ExportDecisionAudit audit, IDecisionLogArchive archive, TimeProvider timeProvider)
{
    public async Task<IReadOnlyList<ArchivedDecisionLog>> ArchiveFinishedDaysAsync(int daysToCatchUp, CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        var archived = new List<ArchivedDecisionLog>();
        for (var daysAgo = daysToCatchUp; daysAgo >= 1; daysAgo--)
        {
            archived.Add(await ArchiveAsync(today.AddDays(-daysAgo), cancellationToken));
        }

        return archived;
    }

    private async Task<ArchivedDecisionLog> ArchiveAsync(DateOnly day, CancellationToken cancellationToken)
    {
        var content = await ContentOfAsync(day, cancellationToken);
        var file = DecisionLogFile.Of(day, content);
        var kept = await archive.PathsOfAsync(day, cancellationToken);
        if (kept.Contains(file.RelativePath) || !await archive.KeepAsync(file, content, cancellationToken))
        {
            return new ArchivedDecisionLog(file, DecisionLogOutcome.AlreadyArchived);
        }

        return new ArchivedDecisionLog(file, kept.Count == 0 ? DecisionLogOutcome.Archived : DecisionLogOutcome.Completed);
    }

    private async Task<byte[]> ContentOfAsync(DateOnly day, CancellationToken cancellationToken)
    {
        var midnight = new DateTimeOffset(day, TimeOnly.MinValue, TimeSpan.Zero);
        var content = new StringBuilder();
        await foreach (var line in audit.LinesAsync(midnight, midnight.AddDays(1), cancellationToken))
        {
            content.Append(line).Append('\n');
        }

        return Encoding.UTF8.GetBytes(content.ToString());
    }
}
