using System.Runtime.CompilerServices;
using RequestHistory.Entities;

namespace RequestHistory.UseCases;

public interface IDeskDecisionArchive
{
    Task<bool> KeepAsync(DeskDecision decision, CancellationToken cancellationToken);

    IAsyncEnumerable<DeskDecision> DecidedBetweenAsync(DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken);
}

public sealed class ArchiveDeskDecision(IDeskDecisionArchive archive)
{
    public async Task<ArchivingOutcome> ArchiveAsync(DeskDecision decision, CancellationToken cancellationToken) =>
        await archive.KeepAsync(decision, cancellationToken) ? ArchivingOutcome.Archived : ArchivingOutcome.AlreadyArchived;
}

public sealed class ExportDeskDecisions(IDeskDecisionArchive archive)
{
    public async IAsyncEnumerable<string> LinesAsync(DateTimeOffset from, DateTimeOffset before, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        yield return DeskDecision.Header;
        await foreach (var decision in archive.DecidedBetweenAsync(from, before, cancellationToken))
        {
            yield return decision.Line;
        }
    }
}
