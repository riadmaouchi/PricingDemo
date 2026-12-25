using MarketHistory.Entities;
using MarketHistory.UseCases;
using Parquet;
using Parquet.Serialization;

namespace MarketHistory.Adapters.Archive;

public abstract class ParquetMarketArchive : IMarketArchive
{
    public static readonly ParquetOptions Written = new() { CompressionMethod = CompressionMethod.Zstd };

    public abstract Task<bool> HoldsAsync(MarketArchivePath path, CancellationToken cancellationToken);

    public Task WriteSpotTicksAsync(MarketArchivePath path, IReadOnlyList<RecordedSpotTick> ticks, CancellationToken cancellationToken) =>
        WriteAsync(path, ticks.Select(ArchivedSpotTick.Of), cancellationToken);

    public Task WriteOptionSamplesAsync(MarketArchivePath path, IReadOnlyList<RecordedOptionQuote> samples, CancellationToken cancellationToken) =>
        WriteAsync(path, samples.Select(ArchivedOptionSample.Of), cancellationToken);

    public Task WriteTradedSecondsAsync(MarketArchivePath path, IReadOnlyList<RecordedTradedSecond> seconds, CancellationToken cancellationToken) =>
        WriteAsync(path, seconds.Select(ArchivedTradedSecond.Of), cancellationToken);

    protected abstract Task KeepWholeAsync(MarketArchivePath path, Func<Stream, Task> write, CancellationToken cancellationToken);

    private Task WriteAsync<TRow>(MarketArchivePath path, IEnumerable<TRow> rows, CancellationToken cancellationToken)
        where TRow : new() =>
        KeepWholeAsync(path, file => ParquetSerializer.SerializeAsync(rows, file, Written, cancellationToken: cancellationToken), cancellationToken);
}
