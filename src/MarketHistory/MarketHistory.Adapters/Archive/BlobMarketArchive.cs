using Azure.Storage.Blobs;
using MarketHistory.Entities;

namespace MarketHistory.Adapters.Archive;

public sealed class BlobMarketArchive(BlobContainerClient container) : ParquetMarketArchive
{
    public override async Task<bool> HoldsAsync(MarketArchivePath path, CancellationToken cancellationToken) =>
        await container.GetBlobClient(path.RelativePath).ExistsAsync(cancellationToken);

    protected override async Task KeepWholeAsync(MarketArchivePath path, Func<Stream, Task> write, CancellationToken cancellationToken)
    {
        await using var written = File.Create(Path.Combine(Path.GetTempPath(), $"{Guid.CreateVersion7():N}.parquet"), 81_920, FileOptions.DeleteOnClose);
        await write(written);
        written.Position = 0;
        await container.GetBlobClient(path.RelativePath).UploadAsync(written, overwrite: true, cancellationToken);
    }
}
