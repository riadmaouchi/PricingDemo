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
