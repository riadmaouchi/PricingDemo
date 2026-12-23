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

    [JsonPropertyName("bid_amount")]
    [ParquetDecimal(38, 8)]
    public decimal? BidAmount { get; set; }

    [JsonPropertyName("ask_amount")]
    [ParquetDecimal(38, 8)]
    public decimal? AskAmount { get; set; }

    [JsonPropertyName("forward_price")]
    [ParquetDecimal(38, 8)]
    public decimal? ForwardPrice { get; set; }

    [JsonPropertyName("forward_index_price")]
    [ParquetDecimal(38, 8)]
    public decimal? ForwardIndexPrice { get; set; }

    [JsonPropertyName("is_forward_futures_price")]
    public bool? IsForwardFuturesPrice { get; set; }

    private static decimal? ToAHundredMillionth(decimal? value) => value is { } exact ? decimal.Round(exact, 8) : null;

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
            BidAmount = ToAHundredMillionth(sample.BidAmount),
            AskAmount = ToAHundredMillionth(sample.AskAmount),
            ForwardPrice = ToAHundredMillionth(sample.Forward?.Price),
            ForwardIndexPrice = ToAHundredMillionth(sample.Forward?.IndexPrice),
            IsForwardFuturesPrice = sample.Forward?.IsFuturesPrice,
        };
}

public sealed class ArchivedTradedSecond
{
    [JsonPropertyName("underlying_symbol")]
    public string UnderlyingSymbol { get; set; } = "";

    [JsonPropertyName("venue")]
    public string Venue { get; set; } = "";

    [JsonPropertyName("starts_at")]
    [ParquetTimestamp(ParquetTimestampResolution.Microseconds, true)]
    public DateTime StartsAt { get; set; }

    [JsonPropertyName("volume")]
    [ParquetDecimal(38, 8)]
    public decimal Volume { get; set; }

    [JsonPropertyName("low")]
    [ParquetDecimal(38, 8)]
    public decimal Low { get; set; }

    [JsonPropertyName("high")]
    [ParquetDecimal(38, 8)]
    public decimal High { get; set; }

    [JsonPropertyName("volume_weighted_price")]
    [ParquetDecimal(38, 8)]
    public decimal VolumeWeightedPrice { get; set; }

    [JsonPropertyName("trade_count")]
    public int TradeCount { get; set; }

    public static ArchivedTradedSecond Of(RecordedTradedSecond second) =>
        new()
        {
            UnderlyingSymbol = second.UnderlyingSymbol,
            Venue = second.Venue,
            StartsAt = second.StartsAt.UtcDateTime,
            Volume = decimal.Round(second.Volume, 8),
            Low = decimal.Round(second.Low, 8),
            High = decimal.Round(second.High, 8),
            VolumeWeightedPrice = decimal.Round(second.VolumeWeightedPrice, 8),
            TradeCount = second.TradeCount,
        };
}

public sealed class ArchivedTradedSecond
{
    [JsonPropertyName("underlying_symbol")]
    public string UnderlyingSymbol { get; set; } = "";

    [JsonPropertyName("venue")]
    public string Venue { get; set; } = "";

    [JsonPropertyName("starts_at")]
    [ParquetTimestamp(ParquetTimestampResolution.Microseconds, true)]
    public DateTime StartsAt { get; set; }

    [JsonPropertyName("volume")]
    [ParquetDecimal(38, 8)]
    public decimal Volume { get; set; }

    [JsonPropertyName("low")]
    [ParquetDecimal(38, 8)]
    public decimal Low { get; set; }

    [JsonPropertyName("high")]
    [ParquetDecimal(38, 8)]
    public decimal High { get; set; }

    [JsonPropertyName("volume_weighted_price")]
    [ParquetDecimal(38, 8)]
    public decimal VolumeWeightedPrice { get; set; }

    [JsonPropertyName("trade_count")]
    public int TradeCount { get; set; }

    public static ArchivedTradedSecond Of(RecordedTradedSecond second) =>
        new()
        {
            UnderlyingSymbol = second.UnderlyingSymbol,
            Venue = second.Venue,
            StartsAt = second.StartsAt.UtcDateTime,
            Volume = decimal.Round(second.Volume, 8),
            Low = decimal.Round(second.Low, 8),
            High = decimal.Round(second.High, 8),
            VolumeWeightedPrice = decimal.Round(second.VolumeWeightedPrice, 8),
            TradeCount = second.TradeCount,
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

    public Task WriteTradedSecondsAsync(MarketArchivePath path, IReadOnlyList<RecordedTradedSecond> seconds, CancellationToken cancellationToken) =>
        WriteAsync(path, seconds.Select(ArchivedTradedSecond.Of), cancellationToken);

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
