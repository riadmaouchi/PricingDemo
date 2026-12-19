using ContainerReadiness;
using DotNet.Testcontainers.Builders;
using Gateway.RequestLimits;
using StackExchange.Redis;
using Testcontainers.Redis;

namespace Gateway.IntegrationTests;

public sealed class SharedTokenBucketsTests : IAsyncLifetime
{
    private readonly RedisContainer sharedStore = new RedisBuilder("valkey/valkey:8.1").WithWaitStrategy(Wait.ForUnixContainer().AddCustomWaitStrategy(new ValkeyAnswersPing())).Build();

    public async ValueTask InitializeAsync() => await sharedStore.StartAsync(TestContext.Current.CancellationToken);

    public async ValueTask DisposeAsync() => await sharedStore.DisposeAsync();

    private sealed class FrozenTime(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }

    [Fact]
    public async Task Two_gateway_pods_draw_from_one_bucket_per_trader_which_refills_with_time()
    {
        using var firstPodConnection = await ConnectionMultiplexer.ConnectAsync(sharedStore.GetConnectionString());
        using var secondPodConnection = await ConnectionMultiplexer.ConnectAsync(sharedStore.GetConnectionString());
        var time = new FrozenTime(TestClock.Current.GetUtcNow());
        var firstPod = new ValkeySharedTokenBuckets(firstPodConnection, time);
        var secondPod = new ValkeySharedTokenBuckets(secondPodConnection, time);

        var taken = new[]
        {
            await firstPod.TryTakeAsync("trader:ada", 1, 3),
            await secondPod.TryTakeAsync("trader:ada", 1, 3),
            await firstPod.TryTakeAsync("trader:ada", 1, 3),
            await secondPod.TryTakeAsync("trader:ada", 1, 3),
        };

        taken.ShouldBe([true, true, true, false]);
        (await firstPod.TryTakeAsync("trader:grace", 1, 3)).ShouldBe(true);
        time.Now = time.Now.AddSeconds(1);
        (await secondPod.TryTakeAsync("trader:ada", 1, 3)).ShouldBe(true);
        (await firstPod.TryTakeAsync("trader:ada", 1, 3)).ShouldBe(false);
        (await firstPodConnection.GetDatabase().KeyTimeToLiveAsync(ValkeySharedTokenBuckets.KeyOf("trader:ada"))).ShouldNotBeNull();
    }

    [Fact]
    public async Task A_bucket_store_that_cannot_answer_leaves_the_decision_to_the_local_limits()
    {
        var connection = await ConnectionMultiplexer.ConnectAsync(sharedStore.GetConnectionString());
        var pod = new ValkeySharedTokenBuckets(connection, TestClock.Current);
        await connection.DisposeAsync();

        (await pod.TryTakeAsync("trader:ada", 1, 3)).ShouldBeNull();
    }
}
