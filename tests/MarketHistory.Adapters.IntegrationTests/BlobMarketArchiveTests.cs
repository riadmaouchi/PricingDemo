using System.Net;
using System.Net.Sockets;
using Azure.Storage.Blobs;
using ContainerReadiness;
using DotNet.Testcontainers.Builders;
using MarketHistory.Adapters.Archive;
using MarketHistory.Entities;
using Parquet.Serialization;
using Testcontainers.Azurite;

namespace MarketHistory.Adapters.IntegrationTests;

public sealed class BlobMarketArchiveTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Midnight = new(2026, 12, 21, 0, 0, 0, TimeSpan.Zero);
    private static readonly MarketArchivePath Bitcoin = MarketArchivePath.Of(ArchivedKind.SpotTicks, "BTC", new DateOnly(2026, 12, 21));

    private readonly AzuriteContainer storage = new AzuriteBuilder("mcr.microsoft.com/azure-storage/azurite:3.38.0")
        .WithCommand("--skipApiVersionCheck")
        .WithWaitStrategy(Wait.ForUnixContainer().AddCustomWaitStrategy(new BlobStorageAnswers(AzuriteBuilder.BlobPort)))
        .Build();

    private BlobContainerClient container = null!;

    public async ValueTask InitializeAsync()
    {
        await storage.StartAsync(TestContext.Current.CancellationToken);
        container = new BlobContainerClient(await ByAddressAsync(storage.GetConnectionString(), storage.Hostname), "market-archive");
        await container.CreateAsync(cancellationToken: TestContext.Current.CancellationToken);
    }

    public ValueTask DisposeAsync() => storage.DisposeAsync();

    private static async Task<string> ByAddressAsync(string connectionString, string hostname)
    {
        var addresses = await Dns.GetHostAddressesAsync(hostname, AddressFamily.InterNetwork, TestContext.Current.CancellationToken);
        return connectionString.Replace($"//{hostname}:", $"//{addresses[0]}:", StringComparison.Ordinal);
    }

    private async Task<IReadOnlyList<ArchivedSpotTick>> ReadAsync(MarketArchivePath path)
    {
        await using var file = new MemoryStream();
        await container.GetBlobClient(path.RelativePath).DownloadToAsync(file, TestContext.Current.CancellationToken);
        file.Position = 0;
        return [.. (await ParquetSerializer.DeserializeAsync<ArchivedSpotTick>(file, cancellationToken: TestContext.Current.CancellationToken)).Data];
    }

    [Fact]
    public async Task A_day_is_one_blob_under_its_kind_underlying_and_day_and_a_day_written_again_replaces_it()
    {
        var archive = new BlobMarketArchive(container);

        (await archive.HoldsAsync(Bitcoin, TestContext.Current.CancellationToken)).ShouldBeFalse();
        await archive.WriteSpotTicksAsync(Bitcoin, [new("BTC", "kraken", 1m, Midnight)], TestContext.Current.CancellationToken);
        await archive.WriteSpotTicksAsync(Bitcoin, [new("BTC", "kraken", 101_234.12345678m, Midnight.AddMilliseconds(1)), new("BTC", "coinbase", 101_235.5m, Midnight.AddHours(23))], TestContext.Current.CancellationToken);

        (await archive.HoldsAsync(Bitcoin, TestContext.Current.CancellationToken)).ShouldBeTrue();
        (await container.GetBlobsAsync(cancellationToken: TestContext.Current.CancellationToken).Select(blob => blob.Name).ToListAsync(TestContext.Current.CancellationToken))
            .ShouldBe(["kind=spot-ticks/underlying=BTC/day=2026-12-21/part.parquet"]);
        (await ReadAsync(Bitcoin)).Select(tick => (tick.Venue, tick.Price)).ShouldBe([("kraken", 101_234.12345678m), ("coinbase", 101_235.5m)]);
    }

    [Fact]
    public async Task A_quiet_day_is_held_as_an_empty_file()
    {
        var archive = new BlobMarketArchive(container);
        var quiet = Bitcoin with { UnderlyingSymbol = "ETH" };

        await archive.WriteSpotTicksAsync(quiet, [], TestContext.Current.CancellationToken);

        (await archive.HoldsAsync(quiet, TestContext.Current.CancellationToken)).ShouldBeTrue();
        (await ReadAsync(quiet)).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_day_whose_export_is_interrupted_is_not_held()
    {
        var archive = new BlobMarketArchive(container);
        using var interrupted = new CancellationTokenSource();
        await interrupted.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => archive.WriteSpotTicksAsync(Bitcoin, [new("BTC", "kraken", 1m, Midnight)], interrupted.Token));

        (await archive.HoldsAsync(Bitcoin, TestContext.Current.CancellationToken)).ShouldBeFalse();
    }
}
