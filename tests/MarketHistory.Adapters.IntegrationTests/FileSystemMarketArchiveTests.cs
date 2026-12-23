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
}
