using DotNet.Testcontainers.Configurations;
using DotNet.Testcontainers.Containers;

namespace MarketHistory.Adapters.IntegrationTests;

public sealed class BlobStorageAnswers(int port) : IWaitUntil
{
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(2) };

    public async Task<bool> UntilAsync(IContainer container)
    {
        try
        {
            using var answer = await Client.GetAsync(new UriBuilder(Uri.UriSchemeHttp, container.Hostname, container.GetMappedPublicPort(port)).Uri);
            return true;
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        {
            return false;
        }
    }
}
