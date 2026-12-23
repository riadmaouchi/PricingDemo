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
    [ParquetTimestamp(ParquetTimestampResolution.Microseconds, true)]
    public DateTime QuotedAt { get; set; }

    public static ArchivedSpotTick Of(RecordedSpotTick tick) =>
        new() { UnderlyingSymbol = tick.UnderlyingSymbol, Venue = tick.Venue, Price = tick.Price, QuotedAt = tick.QuotedAt.UtcDateTime };
}

public sealed class ArchivedOptionSample
{
    [JsonPropertyName("underlying_symbol")]
    public string UnderlyingSymbol { get; set; } = "";

    [JsonPropertyName("expiry_date")]
    public DateOnly ExpiryDate { get; set; }

    [JsonPropertyName("venue")]
    public string Venue { get; set; } = "";

    [JsonPropertyName("venue_symbol")]
    public string VenueSymbol { get; set; } = "";

    [JsonPropertyName("strike")]
    [ParquetDecimal(38, 8)]
    public decimal Strike { get; set; }

    [JsonPropertyName("right")]
    public string Right { get; set; } = "";

    [JsonPropertyName("bid_price")]
    [ParquetDecimal(38, 8)]
    public decimal? BidPrice { get; set; }

    [JsonPropertyName("ask_price")]
    [ParquetDecimal(38, 8)]
    public decimal? AskPrice { get; set; }

    [JsonPropertyName("mark_price")]
    [ParquetDecimal(38, 8)]
    public decimal? MarkPrice { get; set; }

    [JsonPropertyName("mark_implied_volatility")]
    public double? MarkImpliedVolatility { get; set; }

    [JsonPropertyName("sampled_at")]
    [ParquetTimestamp(ParquetTimestampResolution.Microseconds, true)]
    public DateTime SampledAt { get; set; }

    public static ArchivedOptionSample Of(RecordedOptionQuote sample) =>
        new()
        {
            UnderlyingSymbol = sample.UnderlyingSymbol,
            ExpiryDate = sample.ExpiryDate,
            Venue = sample.Venue,
            VenueSymbol = sample.VenueSymbol,
            Strike = sample.Strike,
            Right = sample.Right,
            BidPrice = sample.BidPrice,
            AskPrice = sample.AskPrice,
            MarkPrice = sample.MarkPrice,
            MarkImpliedVolatility = sample.MarkImpliedVolatility,
            SampledAt = sample.SampledAt.UtcDateTime,
        };
}

public sealed class FileSystemMarketArchive(string root) : IMarketArchive
{
    public static readonly ParquetOptions Written = new() { CompressionMethod = CompressionMethod.Zstd };

    public Task<bool> HoldsAsync(MarketArchivePath path, CancellationToken cancellationToken) =>
        Task.FromResult(File.Exists(FullPathOf(path)));

    public Task WriteSpotTicksAsync(MarketArchivePath path, IReadOnlyList<RecordedSpotTick> ticks, CancellationToken cancellationToken) =>
        WriteAsync(path, ticks.Select(ArchivedSpotTick.Of), cancellationToken);

    public Task WriteOptionSamplesAsync(MarketArchivePath path, IReadOnlyList<RecordedOptionQuote> samples, CancellationToken cancellationToken) =>
        WriteAsync(path, samples.Select(ArchivedOptionSample.Of), cancellationToken);

    private async Task WriteAsync<TRow>(MarketArchivePath path, IEnumerable<TRow> rows, CancellationToken cancellationToken)
        where TRow : new()
    {
        var target = FullPathOf(path);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        var written = $"{target}.{Guid.CreateVersion7():N}.partial";
        await using (var file = File.Create(written))
        {
            await ParquetSerializer.SerializeAsync(rows, file, Written, cancellationToken: cancellationToken);
        }

        File.Move(written, target, overwrite: true);
    }

    public string FullPathOf(MarketArchivePath path) => Path.Combine(root, path.RelativePath);
}
