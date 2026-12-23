using MarketHistory.Adapters.Archive;
using MarketHistory.Entities;
using Parquet.Serialization;

namespace MarketHistory.Adapters.IntegrationTests;

public sealed class FileSystemMarketArchiveTests : IDisposable
{
    private static readonly DateTimeOffset Midnight = new(2026, 12, 21, 0, 0, 0, TimeSpan.Zero);

    private readonly string root = Path.Combine(Path.GetTempPath(), $"market-archive-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task A_day_of_spot_ticks_is_written_in_parquet_and_read_back_as_it_was_recorded()
    {
        var archive = new FileSystemMarketArchive(root);
        var path = MarketArchivePath.Of(ArchivedKind.SpotTicks, "BTC", DateOnly.FromDateTime(Midnight.UtcDateTime));
        RecordedSpotTick[] ticks =
        [
            new("BTC", "kraken", 101_234.12345678m, Midnight.AddMilliseconds(1)),
            new("BTC", "coinbase", 101_235.5m, Midnight.AddHours(23).AddMinutes(59)),
        ];

        (await archive.HoldsAsync(path, TestContext.Current.CancellationToken)).ShouldBeFalse();
        await archive.WriteSpotTicksAsync(path, ticks, TestContext.Current.CancellationToken);
        await archive.WriteSpotTicksAsync(path, ticks, TestContext.Current.CancellationToken);

        (await archive.HoldsAsync(path, TestContext.Current.CancellationToken)).ShouldBeTrue();
        archive.FullPathOf(path).ShouldEndWith(Path.Combine("kind=spot-ticks", "underlying=BTC", "day=2026-12-21", "part.parquet"));
        Directory.GetFiles(Path.GetDirectoryName(archive.FullPathOf(path))!).ShouldHaveSingleItem();
        await using var file = File.OpenRead(archive.FullPathOf(path));
        var read = await ParquetSerializer.DeserializeAsync<ArchivedSpotTick>(file, cancellationToken: TestContext.Current.CancellationToken);
        read.Schema.DataFields.Select(field => field.Name).ShouldBe(["underlying_symbol", "venue", "price", "quoted_at"]);
        read.Data.Select(tick => (tick.UnderlyingSymbol, tick.Venue, tick.Price, new DateTimeOffset(DateTime.SpecifyKind(tick.QuotedAt, DateTimeKind.Utc))))
            .ShouldBe([("BTC", "kraken", 101_234.12345678m, Midnight.AddMilliseconds(1)), ("BTC", "coinbase", 101_235.5m, Midnight.AddHours(23).AddMinutes(59))]);
    }

    [Fact]
    public async Task A_quiet_day_is_archived_as_an_empty_file_so_it_is_not_exported_again()
    {
        var archive = new FileSystemMarketArchive(root);
        var path = MarketArchivePath.Of(ArchivedKind.SpotTicks, "ETH", new DateOnly(2026, 12, 21));

        await archive.WriteSpotTicksAsync(path, [], TestContext.Current.CancellationToken);

        (await archive.HoldsAsync(path, TestContext.Current.CancellationToken)).ShouldBeTrue();
        await using var file = File.OpenRead(archive.FullPathOf(path));
        (await ParquetSerializer.DeserializeAsync<ArchivedSpotTick>(file, cancellationToken: TestContext.Current.CancellationToken)).Data.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_day_of_option_samples_is_written_in_parquet_with_its_missing_sides_left_empty()
    {
        var archive = new FileSystemMarketArchive(root);
        var path = MarketArchivePath.Of(ArchivedKind.OptionSamples, "BTC", DateOnly.FromDateTime(Midnight.UtcDateTime));
        RecordedOptionQuote[] samples =
        [
            new("BTC", new DateOnly(2026, 12, 25), "deribit", "BTC-25DEC26-100000-C", 100_000m, "Call", 0.0505m, 0.0510m, 0.0507m, 0.61, Midnight.AddSeconds(1), 12.5m, 3m, new RecordedForward(100_250.1234567891m, 100_000m, true)),
            new("BTC", new DateOnly(2026, 12, 25), "okx", "BTC-USD-261225-100000-P", 100_000m, "Put", null, 3_250.5m, null, null, Midnight.AddSeconds(2)),
        ];

        await archive.WriteOptionSamplesAsync(path, samples, TestContext.Current.CancellationToken);

        archive.FullPathOf(path).ShouldEndWith(Path.Combine("kind=option-samples", "underlying=BTC", "day=2026-12-21", "part.parquet"));
        await using var file = File.OpenRead(archive.FullPathOf(path));
        var read = await ParquetSerializer.DeserializeAsync<ArchivedOptionSample>(file, cancellationToken: TestContext.Current.CancellationToken);
        read.Schema.DataFields.Select(field => field.Name).ShouldBe(["underlying_symbol", "expiry_date", "venue", "venue_symbol", "strike", "right", "bid_price", "ask_price", "mark_price", "mark_implied_volatility", "sampled_at", "bid_amount", "ask_amount", "forward_price", "forward_index_price", "is_forward_futures_price"]);
        read.Data.Select(sample => (sample.BidAmount, sample.AskAmount, sample.ForwardPrice, sample.ForwardIndexPrice, sample.IsForwardFuturesPrice))
            .ShouldBe([(12.5m, 3m, 100_250.12345679m, 100_000m, true), (null, null, null, null, null)]);
        read.Data.Select(sample => (sample.UnderlyingSymbol, sample.Venue, sample.Strike, sample.Right)).ShouldBe([("BTC", "deribit", 100_000m, "Call"), ("BTC", "okx", 100_000m, "Put")]);
        read.Data.Select(sample => (sample.VenueSymbol, sample.ExpiryDate, sample.BidPrice, sample.AskPrice, sample.MarkPrice, sample.MarkImpliedVolatility, new DateTimeOffset(DateTime.SpecifyKind(sample.SampledAt, DateTimeKind.Utc))))
            .ShouldBe(
            [
                ("BTC-25DEC26-100000-C", new DateOnly(2026, 12, 25), (decimal?)0.0505m, (decimal?)0.0510m, (decimal?)0.0507m, (double?)0.61, Midnight.AddSeconds(1)),
                ("BTC-USD-261225-100000-P", new DateOnly(2026, 12, 25), null, 3_250.5m, null, null, Midnight.AddSeconds(2)),
            ]);
    }

    [Fact]
    public async Task A_day_of_traded_volume_is_written_in_parquet_to_a_hundred_millionth()
    {
        var archive = new FileSystemMarketArchive(root);
        var path = MarketArchivePath.Of(ArchivedKind.TradedVolume, "BTC", DateOnly.FromDateTime(Midnight.UtcDateTime));

        await archive.WriteTradedSecondsAsync(path, [new RecordedTradedSecond("BTC", "kraken", Midnight.AddSeconds(1), 0.000525m, 47_063.8m, 47_064m, 47_063.9123456789m, 3)], TestContext.Current.CancellationToken);

        await using var file = File.OpenRead(archive.FullPathOf(path));
        var read = await ParquetSerializer.DeserializeAsync<ArchivedTradedSecond>(file, cancellationToken: TestContext.Current.CancellationToken);
        read.Schema.DataFields.Select(field => field.Name).ShouldBe(["underlying_symbol", "venue", "starts_at", "volume", "low", "high", "volume_weighted_price", "trade_count"]);
        var second = read.Data.ShouldHaveSingleItem();
        (second.UnderlyingSymbol, second.Venue, second.Volume, second.Low, second.High, second.VolumeWeightedPrice, second.TradeCount).ShouldBe(("BTC", "kraken", 0.000525m, 47_063.8m, 47_064m, 47_063.91234568m, 3));
        new DateTimeOffset(DateTime.SpecifyKind(second.StartsAt, DateTimeKind.Utc)).ShouldBe(Midnight.AddSeconds(1));
    }
}
