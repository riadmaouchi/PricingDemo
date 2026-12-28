using System.Net;
using System.Net.Sockets;
using System.Text;
using Azure.Storage.Blobs;
using ContainerReadiness;
using DotNet.Testcontainers.Builders;
using RequestHistory.Adapters.DecisionLog;
using RequestHistory.Entities;
using Testcontainers.Azurite;

namespace RequestHistory.Api.IntegrationTests;

public sealed class BlobDecisionLogArchiveTests : IAsyncLifetime
{
    private static readonly DateOnly Day = new(2026, 12, 26);

    private readonly AzuriteContainer storage = new AzuriteBuilder("mcr.microsoft.com/azure-storage/azurite:3.38.0")
        .WithCommand("--skipApiVersionCheck")
        .WithWaitStrategy(Wait.ForUnixContainer().AddCustomWaitStrategy(new BlobStorageAnswers(AzuriteBuilder.BlobPort)))
        .Build();

    private BlobContainerClient container = null!;

    public async ValueTask InitializeAsync()
    {
        await storage.StartAsync(TestContext.Current.CancellationToken);
        var addresses = await Dns.GetHostAddressesAsync(storage.Hostname, AddressFamily.InterNetwork, TestContext.Current.CancellationToken);
        container = new BlobContainerClient(storage.GetConnectionString().Replace($"//{storage.Hostname}:", $"//{addresses[0]}:", StringComparison.Ordinal), "decision-log");
        await container.CreateAsync(cancellationToken: TestContext.Current.CancellationToken);
    }

    public ValueTask DisposeAsync() => storage.DisposeAsync();

    [Fact]
    public async Task A_file_is_kept_as_first_written_and_listed_under_its_day_only()
    {
        var archive = new BlobDecisionLogArchive(container);
        var first = DecisionLogFile.Of(Day, "first"u8);
        var second = DecisionLogFile.Of(Day, "second"u8);
        var nextDay = DecisionLogFile.Of(Day.AddDays(1), "first"u8);

        (await archive.KeepAsync(first, Encoding.UTF8.GetBytes("first"), TestContext.Current.CancellationToken)).ShouldBeTrue();
        (await archive.KeepAsync(first, Encoding.UTF8.GetBytes("written over"), TestContext.Current.CancellationToken)).ShouldBeFalse();
        (await archive.KeepAsync(second, Encoding.UTF8.GetBytes("second"), TestContext.Current.CancellationToken)).ShouldBeTrue();
        await archive.KeepAsync(nextDay, Encoding.UTF8.GetBytes("first"), TestContext.Current.CancellationToken);

        (await archive.PathsOfAsync(Day, TestContext.Current.CancellationToken)).ShouldBe([first.RelativePath, second.RelativePath], ignoreOrder: true);
        var kept = await container.GetBlobClient(first.RelativePath).DownloadContentAsync(TestContext.Current.CancellationToken);
        kept.Value.Content.ToString().ShouldBe("first");
    }
}
