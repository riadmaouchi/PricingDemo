using ContainerReadiness;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Networks;
using StackExchange.Redis;
using Testcontainers.Redis;
using Testcontainers.Toxiproxy;

namespace Pricing.Silo.IntegrationTests;

public sealed class CutDeskStore : IAsyncDisposable
{
    private const string StoreAlias = "desk-state";
    private const ushort ControlPort = 8474;
    private const ushort StorePort = 8666;

    private readonly INetwork network = new NetworkBuilder().Build();
    private readonly RedisContainer store;
    private readonly ToxiproxyContainer proxy;
    private readonly HttpClient control = new();

    public CutDeskStore()
    {
        store = new RedisBuilder("valkey/valkey:8.1")
            .WithNetwork(network)
            .WithNetworkAliases(StoreAlias)
            .WithWaitStrategy(Wait.ForUnixContainer().AddCustomWaitStrategy(new ValkeyAnswersPing()))
            .Build();
        proxy = new ToxiproxyBuilder("ghcr.io/shopify/toxiproxy:2.12.0").WithNetwork(network).Build();
    }

    public ConfigurationOptions ConnectionThroughTheProxy() =>
        ConfigurationOptions.Parse($"{proxy.Hostname}:{proxy.GetMappedPublicPort(StorePort)},abortConnect=false");

    public async Task StartAsync()
    {
        await Task.WhenAll(store.StartAsync(), proxy.StartAsync());
        control.BaseAddress = new Uri($"http://{proxy.Hostname}:{proxy.GetMappedPublicPort(ControlPort)}");
        await SendAsync(HttpMethod.Post, "/proxies", new { name = StoreAlias, listen = $"0.0.0.0:{StorePort}", upstream = $"{StoreAlias}:6379", enabled = true });
    }

    public Task CutAsync() => SendAsync(HttpMethod.Post, $"/proxies/{StoreAlias}", new { enabled = false });

    public Task RepairAsync() => SendAsync(HttpMethod.Post, $"/proxies/{StoreAlias}", new { enabled = true });

    public Task HoldTheAnswersAsync() =>
        SendAsync(HttpMethod.Post, $"/proxies/{StoreAlias}/toxics", new { name = "answers", type = "timeout", stream = "downstream", attributes = new { timeout = 0 } });

    public Task ReleaseTheAnswersAsync() => SendAsync(HttpMethod.Delete, $"/proxies/{StoreAlias}/toxics/answers", null);

    public async Task<bool> HoldsAsync(string text)
    {
        await using var direct = await ConnectionMultiplexer.ConnectAsync(store.GetConnectionString());
        var database = direct.GetDatabase();
        foreach (var key in direct.GetServer(direct.GetEndPoints()[0]).Keys(pattern: "*journal*:data"))
        {
            if (((string?)await database.StringGetAsync(key))?.Contains(text, StringComparison.Ordinal) == true)
            {
                return true;
            }
        }

        return false;
    }

    public async ValueTask DisposeAsync()
    {
        control.Dispose();
        await proxy.DisposeAsync();
        await store.DisposeAsync();
        await network.DisposeAsync();
    }

    private async Task SendAsync(HttpMethod method, string path, object? body)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Content = body is null ? null : JsonContent.Create(body);
        using var answer = await control.SendAsync(request, TestContext.Current.CancellationToken);
        answer.EnsureSuccessStatusCode();
    }
}
