using ContainerReadiness;
using DotNet.Testcontainers.Builders;
using Gateway.DeskPreferences;
using StackExchange.Redis;
using Testcontainers.Redis;

namespace Gateway.IntegrationTests;

public sealed class FavouriteChainBookTests : IAsyncLifetime
{
    private readonly RedisContainer sharedStore = new RedisBuilder("valkey/valkey:8.1").WithWaitStrategy(Wait.ForUnixContainer().AddCustomWaitStrategy(new ValkeyAnswersPing())).Build();

    public async ValueTask InitializeAsync() => await sharedStore.StartAsync(TestContext.Current.CancellationToken);

    public async ValueTask DisposeAsync() => await sharedStore.DisposeAsync();

    [Fact]
    public async Task Favourites_saved_through_one_gateway_pod_are_read_by_another()
    {
        using var firstPodConnection = await ConnectionMultiplexer.ConnectAsync(sharedStore.GetConnectionString());
        using var secondPodConnection = await ConnectionMultiplexer.ConnectAsync(sharedStore.GetConnectionString());
        var firstPod = new ValkeyFavouriteChainBook(firstPodConnection);
        var secondPod = new ValkeyFavouriteChainBook(secondPodConnection);

        await firstPod.SaveAsync("trader-1", [new FavouriteChain("BTC", "2026-12-25")]);
        await secondPod.SaveAsync("trader-2", [new FavouriteChain("ETH", "2027-03-26")]);

        (await secondPod.ReadAsync("trader-1")).ShouldBe([new FavouriteChain("BTC", "2026-12-25")]);
        (await firstPod.ReadAsync("trader-2")).ShouldBe([new FavouriteChain("ETH", "2027-03-26")]);
        (await firstPod.ReadAsync("trader-3")).ShouldBeEmpty();
    }

    [Fact]
    public async Task The_latest_save_replaces_the_previous_favourites()
    {
        using var connection = await ConnectionMultiplexer.ConnectAsync(sharedStore.GetConnectionString());
        var book = new ValkeyFavouriteChainBook(connection);

        await book.SaveAsync("trader-1", [new FavouriteChain("BTC", "2026-12-25"), new FavouriteChain("BTC", "2027-01-29")]);
        await book.SaveAsync("trader-1", []);

        (await book.ReadAsync("trader-1")).ShouldBeEmpty();
    }
}
