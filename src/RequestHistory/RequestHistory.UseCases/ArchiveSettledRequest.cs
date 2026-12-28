using System.Runtime.CompilerServices;
using RequestHistory.Entities;

namespace RequestHistory.UseCases;

public enum ArchivingOutcome
{
    Archived,
    AlreadyArchived,
}

public sealed class ArchiveSettledRequest(IRequestArchive archive)
{
    public async Task<ArchivingOutcome> ArchiveAsync(ArchivedRequest request, CancellationToken cancellationToken)
    {
        if (await archive.HasArchivedAsync(request.RequestId, cancellationToken))
        {
            return ArchivingOutcome.AlreadyArchived;
        }

        try
        {
            await archive.ArchiveAsync(request, cancellationToken);
            return ArchivingOutcome.Archived;
        }
        catch (RequestAlreadyArchivedException)
        {
            return ArchivingOutcome.AlreadyArchived;
        }
    }
}

public sealed class BrowseRequestHistory(IRequestArchive archive)
{
    public Task<IReadOnlyList<ArchivedRequest>> BrowseAsync(RequestHistoryQuery query, CancellationToken cancellationToken) =>
        archive.BrowseAsync(query, cancellationToken);
}

public sealed class ExportDecisionAudit(IRequestArchive archive)
{
    public async IAsyncEnumerable<string> LinesAsync(DateTimeOffset from, DateTimeOffset before, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        yield return DecisionAudit.Header;
        await foreach (var request in archive.SettledBetweenAsync(from, before, cancellationToken))
        {
            foreach (var line in DecisionAudit.LinesOf(request))
            {
                yield return line;
            }
        }
    }
}

public sealed class SummarizeClientProfits(IRequestArchive archive, IContractMultipliers contractMultipliers)
{
    public async Task<IReadOnlyList<ClientProfit>> SummarizeAsync(DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken) =>
        ClientProfits.Of(await archive.SettledBetweenAsync(from, before, cancellationToken).ToListAsync(cancellationToken), contractMultipliers.Of);
}

public sealed class SummarizeClientMarkOuts(IRequestArchive archive, IContractMultipliers contractMultipliers)
{
    public async Task<IReadOnlyList<ClientMarkOut>> SummarizeAsync(DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken)
    {
        var settled = new List<ArchivedRequest>();
        await foreach (var request in archive.SettledBetweenAsync(from, before, cancellationToken))
        {
            settled.Add(request);
        }

        return ClientMarkOuts.Of(settled, contractMultipliers.Of);
    }
}
