using MarketHistory.Entities;

namespace MarketHistory.Adapters.Archive;

public sealed class FileSystemMarketArchive(string root) : ParquetMarketArchive
{
    public override Task<bool> HoldsAsync(MarketArchivePath path, CancellationToken cancellationToken) =>
        Task.FromResult(File.Exists(FullPathOf(path)));

    public string FullPathOf(MarketArchivePath path) => Path.Combine(root, path.RelativePath);

    protected override async Task KeepWholeAsync(MarketArchivePath path, Func<Stream, Task> write, CancellationToken cancellationToken)
    {
        var target = FullPathOf(path);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        var written = $"{target}.{Guid.CreateVersion7():N}.partial";
        await using (var file = File.Create(written))
        {
            await write(file);
        }

        File.Move(written, target, overwrite: true);
    }
}
