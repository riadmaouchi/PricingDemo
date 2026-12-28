using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using RequestHistory.Entities;
using RequestHistory.UseCases;

namespace RequestHistory.Adapters.DecisionLog;

public sealed class BlobDecisionLogArchive(BlobContainerClient container) : IDecisionLogArchive
{
    public async Task<IReadOnlyList<string>> PathsOfAsync(DateOnly day, CancellationToken cancellationToken) =>
        await container.GetBlobsAsync(new GetBlobsOptions { Prefix = DecisionLogFile.FolderOf(day) }, cancellationToken)
            .Select(blob => blob.Name)
            .ToListAsync(cancellationToken);

    public async Task<bool> KeepAsync(DecisionLogFile file, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        var onlyWhenAbsent = new BlobUploadOptions
        {
            Conditions = new BlobRequestConditions { IfNoneMatch = ETag.All },
            HttpHeaders = new BlobHttpHeaders { ContentType = "text/csv; charset=utf-8" },
        };
        try
        {
            await container.GetBlobClient(file.RelativePath).UploadAsync(BinaryData.FromBytes(content), onlyWhenAbsent, cancellationToken);
            return true;
        }
        catch (RequestFailedException exception) when (exception.ErrorCode == BlobErrorCode.BlobAlreadyExists)
        {
            return false;
        }
    }
}
