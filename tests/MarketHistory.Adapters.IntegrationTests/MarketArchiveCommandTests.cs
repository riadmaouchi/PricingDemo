using MarketHistory.Adapters.Archive;
using MarketHistory.UseCases;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace MarketHistory.Adapters.IntegrationTests;

public sealed class MarketArchiveCommandTests
{
    private static ServiceProvider ServicesWith(params (string Name, string Value)[] settings)
    {
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Configuration.AddInMemoryCollection(settings.Select(setting => KeyValuePair.Create($"MarketHistory:Archive:{setting.Name}", (string?)setting.Value)));
        builder.AddMarketArchive();
        return builder.Services.BuildServiceProvider();
    }

    [Fact]
    public async Task The_archive_is_the_blob_container_named_or_the_directory()
    {
        await using var inAzure = ServicesWith(("BlobContainer", "https://pricing.blob.core.windows.net/market-archive"));
        await using var onAVolume = ServicesWith(("Directory", "/archive"));

        inAzure.GetRequiredService<IMarketArchive>().ShouldBeOfType<BlobMarketArchive>();
        onAVolume.GetRequiredService<IMarketArchive>().ShouldBeOfType<FileSystemMarketArchive>();
    }

    [Fact]
    public async Task Two_archives_or_none_are_refused()
    {
        await using var both = ServicesWith(("BlobContainer", "https://pricing.blob.core.windows.net/market-archive"), ("Directory", "/archive"));
        await using var none = ServicesWith();

        Should.Throw<OptionsValidationException>(() => both.GetRequiredService<IMarketArchive>()).Message.ShouldContain("never both");
        (await Should.ThrowAsync<InvalidOperationException>(() => none.ArchiveFinishedMarketDaysAsync(TestContext.Current.CancellationToken))).Message.ShouldContain("neither a directory nor a blob container");
    }
}
