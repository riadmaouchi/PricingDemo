using System.Text.Json.Serialization;
using MarketHistory.Entities;
using MarketHistory.UseCases;
using Parquet;
using Parquet.Serialization;
using Parquet.Serialization.Attributes;

namespace MarketHistory.Adapters.Archive;

public sealed class ArchivedSpotTick
{
    [JsonPropertyName("underlying_symbol")]
    public string UnderlyingSymbol { get; set; } = "";

    [JsonPropertyName("venue")]
    public string Venue { get; set; } = "";

    [JsonPropertyName("price")]
    [ParquetDecimal(38, 8)]
    public decimal Price { get; set; }

    [JsonPropertyName("quoted_at")]
    [ParquetTimestamp(ParquetTimestampResolution.Microseconds, true, true)]
    public DateTime QuotedAt { get; set; }

    public static ArchivedSpotTick Of(RecordedSpotTick tick) =>
        new() { UnderlyingSymbol = tick.UnderlyingSymbol, Venue = tick.Venue, Price = tick.Price, QuotedAt = tick.QuotedAt.UtcDateTime };
}

public sealed class FileSystemMarketArchive(string root) : IMarketArchive
{
    public static readonly ParquetOptions Written = new() { CompressionMethod = CompressionMethod.Zstd };

    public Task<bool> HoldsAsync(MarketArchivePath path, CancellationToken cancellationToken) =>
        Task.FromResult(File.Exists(FullPathOf(path)));

    public async Task WriteSpotTicksAsync(MarketArchivePath path, IReadOnlyList<RecordedSpotTick> ticks, CancellationToken cancellationToken)
    {
        var target = FullPathOf(path);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        var written = $"{target}.{Guid.CreateVersion7():N}.partial";
        await using (var file = File.Create(written))
        {
            await ParquetSerializer.SerializeAsync(ticks.Select(ArchivedSpotTick.Of), file, Written, cancellationToken: cancellationToken);
        }

        File.Move(written, target, overwrite: true);
    }

    public string FullPathOf(MarketArchivePath path) => Path.Combine(root, path.RelativePath);
}
